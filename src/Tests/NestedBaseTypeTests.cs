using System;
using System.IO;
using System.Reflection;
using Xunit;

namespace ObfuscarTests
{
    public class NestedBaseTypeTests
    {
        // Regression for issue #626: a nested type used as a base type lost its enclosing type in its full name,
        // so skip rules did not match and call sites were not renamed.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NestedBaseTypeKeepsItsFullName(bool withSkipRules)
        {
            string outputPath = TestHelper.OutputPath;
            string rules = withSkipRules
                ? @"<SkipType name='TestClasses.OuterWithDerived/NestedBase' />" +
                  @"<SkipMethod type='TestClasses.OuterWithDerived/NestedBase' name='Reserve' />"
                : string.Empty;
            string xml = string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='KeepPublicApi' value='true' />" +
                @"<Var name='HidePrivateApi' value='true' />" +
                @"<Module file='$(InPath){2}AssemblyWithNestedBaseTypes.dll'>{3}</Module>" +
                @"</Obfuscator>", TestHelper.InputPath, outputPath, Path.DirectorySeparatorChar, rules);

            TestHelper.BuildAndObfuscate("AssemblyWithNestedBaseTypes", string.Empty, xml, useNetFramework: false);

            var assembly = Assembly.LoadFile(Path.GetFullPath(
                Path.Combine(outputPath, "AssemblyWithNestedBaseTypes.dll")));
            var outer = assembly.GetType("TestClasses.OuterWithDerived", true);

            Assert.Equal(true, outer.GetMethod("Run").Invoke(null, new object[] { 1L }));

            if (withSkipRules)
            {
                var nested = outer.GetNestedType("NestedBase", BindingFlags.NonPublic);
                Assert.NotNull(nested);
                Assert.NotNull(nested.GetMethod("Reserve"));
            }
        }
    }
}
