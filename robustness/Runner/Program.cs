using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;

namespace Robustness;

static class Program
{
    static string root, work, tool;

    static int Main(string[] args)
    {
        // Internal mode: check one assembly in a separate process, so a runtime crash is contained.
        if (args is ["verify", var assembly, var dependencies])
            return Verifier.Run(assembly, dependencies);

        root = FindRoot();
        work = Path.Combine(Path.GetTempPath(), "obfuscar-robustness");
        if (Directory.Exists(work))
            Directory.Delete(work, true);
        Directory.CreateDirectory(work);

        if (args is ["samples"])
            return Samples();
        if (args is ["corpus", var input])
            return Corpus(Path.GetFullPath(input));

        Console.Error.WriteLine("usage: Runner samples | Runner corpus <directory with dll files>");
        return 2;
    }

    static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Obfuscar.slnx")))
                return directory.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    // The tool is built from the metadata library submodule, not from the NuGet package.
    static void BuildTool()
    {
        var output = Path.Combine(work, "tool");
        var project = Directory.GetFiles(Path.Combine(root, "src", "GlobalTools"), "*.csproj").Single();
        Must(Exec("dotnet", 600, "build", project, "-f", "net10.0", "-p:UseNuGetPackages=false", "-o", output));
        tool = Path.Combine(output, "GlobalTools.dll");
    }

    static string DotnetRoot() =>
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));

    static string Latest(string directory) =>
        Directory.GetDirectories(directory).OrderBy(d => Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version()).Last();

    static string NetReference() => Directory.GetDirectories(Path.Combine(DotnetRoot(), "packs", "Microsoft.NETCore.App.Ref"), "10.*")
        .Select(d => Path.Combine(d, "ref", "net10.0")).Where(Directory.Exists).Order(StringComparer.Ordinal).Last();

    static string NetStandard20Reference() => Path.Combine(
        Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"),
        "netstandard.library", "2.0.3", "build", "netstandard2.0", "ref");

    static string NetStandard21Reference() =>
        Path.Combine(Latest(Path.Combine(DotnetRoot(), "packs", "NETStandard.Library.Ref")), "ref", "netstandard2.1");

    static int Samples()
    {
        BuildTool();
        var all = "<Var name='KeepPublicApi' value='false'/><Var name='HidePrivateApi' value='true'/>";
        var failed = 0;

        var selfCheck = Build("SelfCheck", "App");
        failed += Sample("self-check/default", selfCheck, "App.dll", "", ["Lib", "App"]);
        failed += Sample("self-check/all", selfCheck, "App.dll", all, ["Lib", "App"]);
        failed += Sample("self-check/no-reuse", selfCheck, "App.dll", all + "<Var name='ReuseNames' value='false'/>", ["Lib", "App"]);
        failed += Sample("self-check/no-hide-strings", selfCheck, "App.dll", all + "<Var name='HideStrings' value='false'/>", ["Lib", "App"]);
        failed += Sample("self-check/unicode", selfCheck, "App.dll", all + "<Var name='UseUnicodeNames' value='true'/>", ["Lib", "App"]);

        var regressions = Build("Regressions", "App");
        var search = Search(NetReference());
        failed += Sample("regressions/all", regressions, "App.dll", all + search, ["App"]);
        failed += Sample("regressions/unicode", regressions, "App.dll", all + "<Var name='UseUnicodeNames' value='true'/>" + search, ["App"]);

        var standard = Build("NetStandard", "Host");
        // netstandard.dll of the .NET reference pack only forwards types.
        failed += Sample("netstandard/forwarding-references", standard, "Host.dll", Search(NetReference()), ["Lib"]);
        failed += Sample("netstandard/library-references", standard, "Host.dll", Search(NetStandard20Reference()), ["Lib"]);

        // The runtime directory forwards types to System.Private.CoreLib.
        failed += Sample("regressions/runtime-directory", regressions, "App.dll", all + Search(RuntimeEnvironment.GetRuntimeDirectory()), ["App"]);

        Console.WriteLine(failed == 0 ? "All samples passed." : $"{failed} sample run(s) failed.");
        return failed == 0 ? 0 : 1;
    }

    static string Search(string path) => $"<AssemblySearchPath path='{SecurityElement.Escape(path)}'/>";

    static string Build(string sample, string project)
    {
        var output = Path.Combine(work, "build", sample);
        Must(Exec("dotnet", 600, "build", Path.Combine(root, "robustness", "Samples", sample, project), "-c", "Release", "-o", output));
        return output;
    }

    static int Sample(string name, string build, string entry, string settings, string[] modules)
    {
        var output = Path.Combine(work, "run", name);
        Directory.CreateDirectory(output);
        foreach (var file in Directory.GetFiles(build))
            File.Copy(file, Path.Combine(output, Path.GetFileName(file)));

        var obfuscated = Path.Combine(output, "obfuscated");
        var obfuscation = Obfuscate(build, obfuscated, settings, modules.Select(m => Path.Combine(build, m + ".dll")), Path.Combine(output, "obfuscar.xml"));
        if (obfuscation.Code != 0)
        {
            Console.WriteLine($"== {name}: obfuscation failed\n{obfuscation.Output}");
            return 1;
        }

        foreach (var module in modules)
            File.Copy(Path.Combine(obfuscated, module + ".dll"), Path.Combine(output, module + ".dll"), true);

        var run = Exec("dotnet", 60, Path.Combine(output, entry));
        var lines = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var summary = lines.LastOrDefault(l => l.StartsWith("SUMMARY "))?.Trim();
        var passed = run.Code == 0 && summary != null && !lines.Any(l => l.StartsWith("FAIL "));
        Console.WriteLine($"== {name}: {summary?["SUMMARY ".Length..] ?? "crashed"}");
        foreach (var line in summary == null ? lines.Take(5) : lines.Where(l => l.StartsWith("FAIL ")))
            Console.WriteLine("   " + line.Trim());
        return passed ? 0 : 1;
    }

    static (int Code, string Output) Obfuscate(string input, string output, string settings, IEnumerable<string> modules, string config)
    {
        var xml = $"<Obfuscator><Var name='InPath' value='{SecurityElement.Escape(input)}'/><Var name='OutPath' value='{SecurityElement.Escape(output)}'/>{settings}" +
                  string.Concat(modules.Select(m => $"<Module file='{SecurityElement.Escape(m)}'/>")) + "</Obfuscator>";
        File.WriteAllText(config, xml);
        return Exec("dotnet", 120, tool, config);
    }

    // Obfuscates every assembly of a directory on its own and checks that all types, signatures,
    // attributes and non-generic method bodies still resolve. Assemblies that fail before
    // obfuscation cannot be assessed and are skipped.
    static int Corpus(string input)
    {
        BuildTool();
        var self = typeof(Program).Assembly.Location;
        var key = Path.Combine(root, "src", "Tests", "Input", "SigningKey.snk");
        var netReference = NetReference();
        var standard20 = NetStandard20Reference();
        var standard21 = NetStandard21Reference();
        var results = new ConcurrentDictionary<string, (string Status, string Detail)>();

        Parallel.ForEach(Directory.GetFiles(input, "*.dll"), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, file =>
        {
            var name = Path.GetFileName(file);
            if (Exec("dotnet", 90, self, "verify", file, input).Code != 0)
            {
                results[name] = ("skipped", "");
                return;
            }

            var directory = Path.Combine(work, "corpus", name);
            Directory.CreateDirectory(directory);
            var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file));
            var reference = text.Contains(".NETStandard,Version=v2.0") ? standard20
                : text.Contains(".NETStandard,Version=v2.1") ? standard21
                : netReference;
            var settings = "<Var name='KeepPublicApi' value='false'/><Var name='HidePrivateApi' value='true'/>" +
                           $"<Var name='KeyFile' value='{SecurityElement.Escape(key)}'/>" + Search(reference) + Search(input);
            var obfuscation = Obfuscate(input, directory, settings, [file], Path.Combine(directory, "obfuscar.xml"));
            if (obfuscation.Code != 0)
            {
                results[name] = ("tool-failed", obfuscation.Output.Split('\n').FirstOrDefault(l => l.Contains("Exception")) ?? "");
                return;
            }

            var check = Exec("dotnet", 90, self, "verify", Path.Combine(directory, name), input);
            results[name] = check.Code == 0 ? ("ok", "") : ("broken", check.Output.Split('\n')[0]);
        });

        foreach (var group in results.GroupBy(r => r.Value.Status).OrderBy(g => g.Key))
            Console.WriteLine($"{group.Key}: {group.Count()}");
        var bad = results.Where(r => r.Value.Status is "broken" or "tool-failed").OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
        foreach (var (name, (status, detail)) in bad)
            Console.WriteLine($"  {status} {name}: {detail.Trim()}");
        Console.WriteLine($"Outputs: {Path.Combine(work, "corpus")}");
        return bad.Count == 0 ? 0 : 1;
    }

    static (int Code, string Output) Exec(string file, int seconds, params string[] arguments)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(seconds * 1000))
        {
            process.Kill(true);
            return (-1, "timeout");
        }

        process.WaitForExit();
        return (process.ExitCode, output.Result + error.Result);
    }

    static void Must((int Code, string Output) result)
    {
        if (result.Code != 0)
            throw new InvalidOperationException(result.Output);
    }
}
