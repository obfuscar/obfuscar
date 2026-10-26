using System;
using System.IO;
using System.Linq;
using Xunit;

namespace ObfuscarTests
{
    public class ForceParamsTests
    {
        private const string TypeName = "TestClasses.PublicClass";

        private static string BuildXml(string outputPath, string forceParams)
        {
            return string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='KeepPublicApi' value='false' />" +
                @"<Module file='$(InPath){2}AssemblyWithForceParams.dll'>" +
				@"<SkipMethod type='" + TypeName + @"' name='Add' />" +
                forceParams +
                @"</Module>" +
                @"</Obfuscator>", TestHelper.InputPath, outputPath, Path.DirectorySeparatorChar);
        }

		private static MethodDefinition GetMethod(string outputPath, string methodName)
		{
			AssemblyDefinition assmDef = AssemblyDefinition.ReadAssembly(Path.Combine(outputPath, "AssemblyWithForceParams.dll"));
			// KeepPublicApi=false renames the type, so find it as the single non-<Module> type instead of by name.
			TypeDefinition type = assmDef.MainModule.Types.Single(t => t.FullName != "<Module>");
			return type.Methods.Single(m => m.Name == methodName);
		}

        [Fact]
        public void ForcesParameterObfuscation()
        {
            string outputPath = TestHelper.OutputPath;
            string xml = BuildXml(outputPath, @"<ForceParams type='" + TypeName + @"' name='Add' />");
            TestHelper.BuildAndObfuscate("AssemblyWithForceParams", string.Empty, xml, useNetFramework: false);
            MethodDefinition forced = GetMethod(outputPath, "Add");
            Assert.All(forced.Parameters, p => Assert.True(string.IsNullOrEmpty(p.Name)));
        }
    }
}
