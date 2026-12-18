using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace ObfuscarTests
{
    // Reference sets which one compilation cannot produce: assemblies are compiled one by one.
    public class ReferenceGraphTests
    {
        [Fact]
        public void MethodsKeepTheirNamesWhenAnInterfaceIsNotFound()
        {
            string input = NewDirectory();
            var dependency = Compile(input, "GoneDependency", "namespace Gone { public interface IGone { void Keep(); } }");
            Compile(input, "GoneUser",
                "public static class Holder { class Impl : Gone.IGone { public void Keep() { } } " +
                "public static void Run() => ((Gone.IGone)new Impl()).Keep(); }", dependency);
            // The dependency which is present at obfuscation time lacks the interface.
            Compile(input, "GoneDependency", "namespace Gone { public class Other { } }");

            string output = Obfuscate(input, "GoneUser");

            Assert.Contains(MethodNames(Path.Combine(output, "GoneUser.dll")), name => name == "Keep");
        }

        [Fact]
        public void AssembliesWhichReferenceEachOtherAreProcessed()
        {
            string input = NewDirectory();
            var stub = Compile(input, "CycleB", "public class B { }");
            var a = Compile(input, "CycleA", "public class A { public B Other; }", stub);
            Compile(input, "CycleB", "public class B { public A Other; }", a);

            string output = Obfuscate(input, "CycleA", "CycleB");

            Assert.True(File.Exists(Path.Combine(output, "CycleA.dll")));
            Assert.True(File.Exists(Path.Combine(output, "CycleB.dll")));
        }

        internal static string NewDirectory()
        {
            string path = Path.GetFullPath(TestHelper.OutputPath);
            Directory.CreateDirectory(path);
            return path;
        }

        internal static string Compile(string directory, string name, string source, params string[] references)
        {
            string path = Path.Combine(directory, name + ".dll");
            var compilation = CSharpCompilation.Create(name,
                new[] {CSharpSyntaxTree.ParseText(source)},
                references.Append(typeof(object).Assembly.Location).Select(r => MetadataReference.CreateFromFile(r)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var result = compilation.Emit(path);
            Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
            return path;
        }

        internal static string Obfuscate(string input, params string[] modules) => Obfuscate(input, false, modules);

        internal static string Obfuscate(string input, bool keepPublicApi, params string[] modules) =>
            Obfuscate(input, keepPublicApi, true, modules);

        internal static string Obfuscate(string input, bool keepPublicApi, bool hidePrivateApi, params string[] modules)
        {
            string output = NewDirectory();
            string xml = $"<Obfuscator><Var name='InPath' value='{input}' /><Var name='OutPath' value='{output}' />" +
                         "<Var name='KeepPublicApi' value='" + (keepPublicApi ? "true" : "false") + "' /><Var name='HidePrivateApi' value='" + (hidePrivateApi ? "true" : "false") + "' />" +
                         string.Concat(modules.Select(m => $"<Module file='{Path.Combine(input, m + ".dll")}' />")) +
                         "</Obfuscator>";
            TestHelper.Obfuscate(xml);
            return output;
        }

        // Read from metadata, as the types cannot be loaded without the interface.
        private static string[] MethodNames(string path)
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            var reader = pe.GetMetadataReader();
            return reader.MethodDefinitions
                .Select(handle => reader.GetString(reader.GetMethodDefinition(handle).Name))
                .ToArray();
        }
    }
}
