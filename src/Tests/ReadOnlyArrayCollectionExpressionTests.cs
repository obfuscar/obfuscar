using System;
using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace ObfuscarTests
{
    public class ReadOnlyArrayCollectionExpressionTests
    {
        [Fact]
        public void CheckReadOnlyArrayFieldNotCorrupted()
        {
            // Coverage for the scenario of issue #621: a collection expression assigned to IEnumerable<T> compiles to
            // a synthesized <>z__ReadOnlyArray<T> type, whose field references must survive renaming.
            string outputPath = TestHelper.OutputPath;
            string xml = string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='KeepPublicApi' value='false' />" +
                @"<Var name='HidePrivateApi' value='true' />" +
                @"<Var name='HideStrings' value='true' />" +
                @"<Var name='ReuseNames' value='false' />" +
                @"<Module file='$(InPath){2}AssemblyWithReadOnlyArrayCollectionExpression.dll'>" +
                @"<SkipMethod type='TestClasses.ReadOnlyArrayCollectionExpressionUser' name='Test' />" +
                @"</Module>" +
                @"</Obfuscator>", TestHelper.InputPath, outputPath, Path.DirectorySeparatorChar);

            TestHelper.BuildAndObfuscate(
                "AssemblyWithReadOnlyArrayCollectionExpression",
                string.Empty,
                xml,
                languageVersion: LanguageVersion.CSharp12,
                useNetFramework: false);

            string assemblyPath = Path.Combine(outputPath, "AssemblyWithReadOnlyArrayCollectionExpression.dll");
            Assembly assembly;
            try
            {
                assembly = Assembly.LoadFile(Path.GetFullPath(assemblyPath));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Failed to load obfuscated assembly: {ex.GetType().Name}: {ex.Message}", ex);
            }

            // Enumerate types (will throw if field references are broken)
            Type[] types = assembly.GetTypes();

            // Invoke Test, which is kept by SkipMethod while the containing type may be renamed.
            MethodInfo test = null;
            foreach (var type in types)
            {
                test = test ?? type.GetMethod("Test", BindingFlags.Public | BindingFlags.Static);
            }

            Assert.NotNull(test);
            Assert.Equal("ok", test.Invoke(null, Array.Empty<object>()));
        }
    }
}