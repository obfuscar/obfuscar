using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace ObfuscarTests
{
    public class NullDefaultParameterTests
    {
        [Fact]
        public void CheckNullDefaultValuesPreserved()
        {
            // Regression for issue #624: `= null` / `= default` constants must survive obfuscation.
            string outputPath = TestHelper.OutputPath;
            string xml = string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='KeepPublicApi' value='true' />" +
                @"<Var name='HidePrivateApi' value='true' />" +
                @"<Module file='$(InPath){2}AssemblyWithNullDefaultParameters.dll' />" +
                @"</Obfuscator>", TestHelper.InputPath, outputPath, Path.DirectorySeparatorChar);

            TestHelper.BuildAndObfuscate("AssemblyWithNullDefaultParameters", string.Empty, xml);

            var assembly = Assembly.LoadFile(Path.GetFullPath(Path.Combine(outputPath, "AssemblyWithNullDefaultParameters.dll")));
            var type = assembly.GetType("TestClasses.NullDefaultParameterUser", true);
            var ctor = type.GetConstructors().Single();
            var parameters = ctor.GetParameters();
            Assert.Equal(3, parameters.Length);
            Assert.All(parameters, p => Assert.True(p.HasDefaultValue, p.Name));
        }
    }
}
