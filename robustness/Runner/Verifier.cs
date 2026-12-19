using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Robustness;

// Loads one assembly and forces the runtime to resolve everything it can without running its code
// (a module initializer can still run when methods are prepared).
static class Verifier
{
    public static int Run(string path, string dependencies)
    {
        var errors = new List<string>();
        var context = new AssemblyLoadContext("verify");
        context.Resolving += (c, name) =>
        {
            var file = Path.Combine(dependencies, name.Name + ".dll");
            return File.Exists(file) ? c.LoadFromAssemblyPath(Path.GetFullPath(file)) : null;
        };

        try
        {
            TokenCheck.Run(path, errors);
            Check(context.LoadFromAssemblyPath(Path.GetFullPath(path)), errors);
        }
        catch (Exception e)
        {
            errors.Add($"<load> {Describe(e)}");
        }

        foreach (var error in errors.Take(50))
            Console.WriteLine(error);
        return errors.Count == 0 ? 0 : 1;
    }

    static void Check(Assembly assembly, List<string> errors)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            errors.AddRange(e.LoaderExceptions.Select(x => $"<types> {Describe(x)}"));
            types = e.Types.Where(t => t != null).ToArray();
        }

        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var type in types)
        {
            void Try(string what, Action action)
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    errors.Add($"{type.FullName} {what}: {Describe(e)}");
                }
            }

            Try("attributes", () => type.GetCustomAttributes(false));
            Try("members", () =>
            {
                foreach (var member in type.GetMembers(all))
                {
                    Try($"{member} attributes", () => member.GetCustomAttributes(false));
                    if (member is not MethodBase method)
                        continue;

                    Try($"{member} parameters", () =>
                    {
                        foreach (var parameter in method.GetParameters())
                        {
                            _ = parameter.ParameterType;
                            parameter.GetCustomAttributesData();
                        }
                    });

                    if (!method.IsAbstract && !typeof(Delegate).IsAssignableFrom(type) && !method.ContainsGenericParameters && !type.ContainsGenericParameters &&
                        (method.Attributes & MethodAttributes.PinvokeImpl) == 0)
                        Try($"{member} body", () => RuntimeHelpers.PrepareMethod(method.MethodHandle));
                }
            });
        }
    }

    static string Describe(Exception e) => $"{e.GetType().Name}: {e.Message.ReplaceLineEndings(" ")}" +
        (e.InnerException == null ? "" : " <- " + Describe(e.InnerException));
}
