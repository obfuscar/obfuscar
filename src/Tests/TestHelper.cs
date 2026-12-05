#region Copyright (c) 2007 Ryan Williams <drcforbin@gmail.com>

/// <copyright>
/// Copyright (c) 2007 Ryan Williams <drcforbin@gmail.com>
/// 
/// Permission is hereby granted, free of charge, to any person obtaining a copy
/// of this software and associated documentation files (the "Software"), to deal
/// in the Software without restriction, including without limitation the rights
/// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
/// copies of the Software, and to permit persons to whom the Software is
/// furnished to do so, subject to the following conditions:
/// 
/// The above copyright notice and this permission notice shall be included in
/// all copies or substantial portions of the Software.
/// 
/// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
/// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
/// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
/// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
/// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
/// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
/// THE SOFTWARE.
/// </copyright>

#endregion

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Xunit;

namespace ObfuscarTests
{
    static class TestHelper
    {
        private sealed class TestPaths
        {
            public TestPaths(string root)
            {
                Root = root;
                InputPath = Path.Combine(root, "Input");
                OutputRoot = Path.Combine(root, "Output");
            }

            public string Root { get; }
            public string InputPath { get; }
            public string OutputRoot { get; }
        }

        private static readonly AsyncLocal<TestPaths> CurrentPaths = new AsyncLocal<TestPaths>();
        private static readonly object PathInitLock = new object();
        private static int outputCount;

        public static string InputPath => GetPaths().InputPath;

        public static string OutputPath => Path.Combine(
            GetPaths().OutputRoot,
            Interlocked.Increment(ref outputCount).ToString());

        public static void CleanInput()
        {
            // clean out inputPath
            try
            {
                foreach (string file in Directory.GetFiles(InputPath, "*.dll"))
                File.Delete(file);
            }
            catch
            {
            }
        }

        private static TestPaths GetPaths()
        {
            if (CurrentPaths.Value != null)
                return CurrentPaths.Value;

            lock (PathInitLock)
            {
                if (CurrentPaths.Value != null)
                    return CurrentPaths.Value;

                var root = Path.Combine(Path.GetTempPath(), "obfuscar-tests", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                SeedTestWorkspace(root);
                CurrentPaths.Value = new TestPaths(root);
            }

            return CurrentPaths.Value;
        }

        private static void SeedTestWorkspace(string root)
        {
            var testsRoot = GetTestsRoot();
            var sourceInput = Path.Combine(testsRoot, "Input");
            var destInput = Path.Combine(root, "Input");
            CopyDirectory(sourceInput, destInput);

            foreach (var file in Directory.GetFiles(testsRoot))
            {
                var destFile = Path.Combine(root, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }
        }

        private static string GetTestsRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "ObfuscarTests.csproj")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "Input")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
        }

        private static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                var destFile = Path.Combine(destDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }

            foreach (var directory in Directory.GetDirectories(sourceDir))
            {
                var destSubdir = Path.Combine(destDir, Path.GetFileName(directory));
                CopyDirectory(directory, destSubdir);
            }
        }
        
        public static void BuildAssembly(string name, string suffix, LanguageVersion languageVersion)
        {
            BuildAssembly(name, suffix, null, null, false, true, languageVersion);
        }

        public static void BuildAssembly(string name, string suffix = null, List<string> customReferences = null,
            string keyFile = null, bool delaySign = false, bool treatWarningsAsErrors = true,
            LanguageVersion languageVersion = LanguageVersion.Latest, bool useNetFramework = true,
            string targetFrameworkVersion = "net48",
            OptimizationLevel optimizationLevel = OptimizationLevel.Debug,
            bool emitPdb = false,
            bool nativePdb = false)
        {
            string dllName = string.IsNullOrEmpty(suffix) ? name : name + suffix;

            string fileName = GetAssemblyPath(dllName);
            if (File.Exists(fileName))
            {
                return;
            }

            string code = File.ReadAllText(Path.Combine(InputPath, name + ".cs"));
            // Parse with specified language version (default is C# 10 to avoid extra attributes in assemblies)
            var tree = SyntaxFactory.ParseSyntaxTree(code, new CSharpParseOptions(languageVersion));

            List<MetadataReference> references = new List<MetadataReference>();

            if (useNetFramework)
            {
                // Find the reference assemblies from NuGet package
                // Typically they're in a path like:
                // ~/.nuget/packages/microsoft.netframework.referenceassemblies.net48/1.0.3/build/.NETFramework/v4.8/
                string nugetPackagesPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".nuget", "packages");
                    
                // This finds the most recent version of the package
                string referenceAssemblyPackageDir = Directory.GetDirectories(
                    Path.Combine(nugetPackagesPath, 
                    $"microsoft.netframework.referenceassemblies.{targetFrameworkVersion}"))
                    .OrderByDescending(d => d)
                    .FirstOrDefault();
                    
                if (referenceAssemblyPackageDir == null)
                {
                    throw new DirectoryNotFoundException(
                        $"Could not find Microsoft.NETFramework.ReferenceAssemblies.{targetFrameworkVersion} NuGet package.");
                }
                
                string frameworkPath = Path.Combine(
                    referenceAssemblyPackageDir,
                    "build", ".NETFramework", 
                    "v" + targetFrameworkVersion.Substring(3, 1) + "." + targetFrameworkVersion.Substring(4));
                    
                // Add core .NET Framework references
                references.Add(MetadataReference.CreateFromFile(Path.Combine(frameworkPath, "mscorlib.dll")));
                references.Add(MetadataReference.CreateFromFile(Path.Combine(frameworkPath, "System.dll")));
                references.Add(MetadataReference.CreateFromFile(Path.Combine(frameworkPath, "System.Core.dll")));
                references.Add(MetadataReference.CreateFromFile(Path.Combine(frameworkPath, "System.Runtime.Serialization.dll")));
                
                // Add other references that your code might need
                string facadesPath = Path.Combine(frameworkPath, "Facades");
                if (Directory.Exists(facadesPath))
                {
                    references.Add(MetadataReference.CreateFromFile(
                        Path.Combine(facadesPath, "System.Runtime.dll")));
                }
            }
            else
            {
                // Use the current runtime's references as before
                var systemRefLocation = typeof(object).GetTypeInfo().Assembly.Location;
                references.Add(MetadataReference.CreateFromFile(systemRefLocation));
                
                var dataContractRefLocation = typeof(DataContractAttribute).GetTypeInfo().Assembly.Location;
                references.Add(MetadataReference.CreateFromFile(dataContractRefLocation));
                
                var consoleRefLocation = typeof(Console).GetTypeInfo().Assembly.Location;
                references.Add(MetadataReference.CreateFromFile(consoleRefLocation));
                
                var attributeRefLocation = Path.Combine(Path.GetDirectoryName(systemRefLocation), "System.Runtime.dll");
                references.Add(MetadataReference.CreateFromFile(attributeRefLocation));
            }

            // Configure compilation options with the key file if provided
            var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithOptimizationLevel(optimizationLevel);

            if (!string.IsNullOrEmpty(keyFile))
            {
                var fullPath = Path.GetFullPath(keyFile);
                compilationOptions = compilationOptions.WithCryptoKeyFile(fullPath)
                    .WithStrongNameProvider(new DesktopStrongNameProvider());
                if (delaySign)
                {
                    compilationOptions = compilationOptions.WithDelaySign(true);
                }
            }

            // Build the compilation with all references
            var compilation = CSharpCompilation.Create(dllName)
            .WithOptions(compilationOptions)
            .AddReferences(references)
            .AddSyntaxTrees(tree);
            
            // Add additional references provided by the caller
            if (customReferences != null)
            {
                foreach (var customRef in customReferences)
                {
                    compilation = compilation.AddReferences(MetadataReference.CreateFromFile(customRef));
                }
            }

            EmitResult compilationResult;
            if (emitPdb)
            {
                using (var dllStream = File.Create(fileName))
                using (var pdbStream = File.Create(Path.ChangeExtension(fileName, "pdb")))
                {
                    compilationResult = compilation.Emit(dllStream, pdbStream,
                        options: new EmitOptions(debugInformationFormat: nativePdb ? DebugInformationFormat.Pdb : DebugInformationFormat.PortablePdb));
                }
            }
            else
            {
                compilationResult = compilation.Emit(fileName);
            }

            if (compilationResult.Success)
            {
                return;
            }

            Assert.Fail("Unable to compile test assembly: " + dllName + ": " + compilationResult.Diagnostics[0].GetMessage());
        }

        public static void BuildAssemblies(LanguageVersion languageVersion = LanguageVersion.Latest, params string[] names)
        {
            BuildAssemblies(languageVersion, true, names);
        }

        public static void BuildAssemblies(LanguageVersion languageVersion, bool useNetFramework, params string[] names)
        {
            var options = new List<string>();
            foreach (var name in names)
            {
                BuildAssembly(name, null, options, languageVersion: languageVersion, useNetFramework: useNetFramework);
                options.Add(GetAssemblyPath(name));
            }
        }

        public static Obfuscar.Obfuscator Obfuscate(string xml, bool hideStrings = false)
        {
            // Tests historically used '$(InPath)' placeholders in XML. The product no
            // longer supports variable substitution; update the test XML here to
            // use absolute input paths so we don't have to change many files.
            if (!string.IsNullOrEmpty(xml))
            {
                // Replace common historical placeholders used in tests with their
                // absolute equivalents so tests don't rely on product-side
                // variable substitution which is intentionally disabled.
                xml = xml.Replace("$(InPath)", InputPath);

                // Extract <Var name='X' value='Y' /> entries and replace $(X)
                // occurrences in the XML with Y. This supports tests that
                // declare variables and then use $(VarName) elsewhere.
                var varRe = new System.Text.RegularExpressions.Regex("<Var\\s+name=['\"](?<name>[^'\"]+)['\"]\\s+value=['\"](?<value>[^'\"]*)['\"]\\s*/>",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                var varDict = new System.Collections.Generic.Dictionary<string, string>();
                foreach (System.Text.RegularExpressions.Match m in varRe.Matches(xml))
                {
                    var name = m.Groups["name"].Value;
                    var value = m.Groups["value"].Value;
                    if (!string.IsNullOrEmpty(value))
                    {
                        xml = xml.Replace("$(" + name + ")", value);
                        varDict[name] = value;
                    }
                }

                // Replace any remaining $(...) placeholders using declared vars
                // or fall back to InputPath for compatibility with historical tests.
                xml = System.Text.RegularExpressions.Regex.Replace(xml, "\\$\\(([^)]+)\\)", (m) =>
                {
                    var n = m.Groups[1].Value;
                    if (varDict.TryGetValue(n, out var v) && !string.IsNullOrEmpty(v))
                        return v;
                    return InputPath;
                });
            }

            Obfuscar.Obfuscator obfuscator = Obfuscar.Obfuscator.CreateFromXml(xml);

            if (hideStrings)
                obfuscator.HideStrings();
            obfuscator.RenameFields();
            obfuscator.RenameParams();
            obfuscator.RenameProperties();
            obfuscator.RenameEvents();
            obfuscator.RenameMethods();
            obfuscator.RenameTypes();
            obfuscator.PostProcessing();
            obfuscator.SaveAssemblies(true);

            return obfuscator;
        }

        public static Obfuscar.Obfuscator BuildAndObfuscate(string name, string suffix, string xml,
            bool hideStrings = false, LanguageVersion languageVersion = LanguageVersion.Latest, bool useNetFramework = true,
            OptimizationLevel optimizationLevel = OptimizationLevel.Debug,
            bool emitPdb = false,
            bool nativePdb = false)
        {
            CleanInput();
            BuildAssembly(name, suffix, languageVersion: languageVersion, useNetFramework: useNetFramework, optimizationLevel: optimizationLevel, emitPdb: emitPdb, nativePdb: nativePdb);
            return Obfuscate(xml, hideStrings);
        }

        public static Obfuscar.Obfuscator BuildAndObfuscate(string[] names, string xml, LanguageVersion languageVersion = LanguageVersion.Latest, bool useNetFramework = true)
        {
            CleanInput();
            BuildAssemblies(languageVersion, useNetFramework, names);
            return Obfuscate(xml);
        }

        private static string GetAssemblyPath(string name)
        {
            return Path.GetFullPath(Path.Combine(InputPath, name + ".dll"));
        }
    }
}
