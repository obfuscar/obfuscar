using System.IO;
using Obfuscar;
using Xunit;

namespace ObfuscarTests
{
    public class FieldAccessLevelTests
    {
        [Theory]
        [InlineData("_private", true)]
        [InlineData("_internal", true)]
        [InlineData("_privateProtected", true)]
        [InlineData("_protected", false)]
        [InlineData("_protectedInternal", false)]
        [InlineData("_public", false)]
        public void KeepPublicApiOnlyKeepsPublicAndProtectedFields(string fieldName, bool shouldRename)
        {
            // Regression for issue #623: internal and private protected fields of a public type
            // were treated as public API because FieldAttributes access levels were tested as flags.
            string xml = string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='KeepPublicApi' value='true' />" +
                @"<Var name='HidePrivateApi' value='true' />" +
                @"<Var name='RenameFields' value='true' />" +
                @"<Module file='$(InPath){2}AssemblyWithFieldAccessLevels.dll' />" +
                @"</Obfuscator>", TestHelper.InputPath, TestHelper.OutputPath, Path.DirectorySeparatorChar);

            Obfuscator item = TestHelper.BuildAndObfuscate("AssemblyWithFieldAccessLevels", string.Empty, xml);

            AssemblyDefinition inputAssembly = AssemblyDefinition.ReadAssembly(
                Path.Combine(TestHelper.InputPath, "AssemblyWithFieldAccessLevels.dll"));
            TypeDefinition type = inputAssembly.MainModule.GetType("TestClasses.FieldAccessLevels");
            FieldDefinition field = type.GetFieldByName(fieldName);

            ObfuscatedThing thing = item.Mapping.GetField(new FieldKey(field));
            if (shouldRename)
            {
                Assert.True(thing.Status == ObfuscationStatus.Renamed, $"{fieldName}: {thing.Status} {thing.StatusText}");
            }
            else
            {
                Assert.True(thing.Status == ObfuscationStatus.Skipped, $"{fieldName}: {thing.Status} {thing.StatusText}");
            }
        }
    }
}
