using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace ObfuscarTests
{
    public class MetadataPreservationTests
    {
        private static string GetXml(string outputPath, params string[] modules)
        {
            var moduleXml = string.Concat(modules.Select(module =>
                string.Format("<Module file='$(InPath){0}{1}.dll'>{2}</Module>",
                    Path.DirectorySeparatorChar,
                    module,
                    module == "AssemblyWithReturnAttributes" ? "<SkipType name='TestClasses.Subject' skipMethods='true' />" : "")));

            return string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='KeepPublicApi' value='false' />" +
                @"<Var name='HidePrivateApi' value='true' />" +
                "{2}" +
                @"</Obfuscator>",
                TestHelper.InputPath, outputPath, moduleXml);
        }

        // Counts the custom attributes on the kinds of rows that were lost in issue #625.
        private static Dictionary<string, int> CountAttributes(string path)
        {
            using var pe = new PEReader(File.OpenRead(path));
            var metadata = pe.GetMetadataReader();
            var returnValues = new HashSet<EntityHandle>(
                metadata.MethodDefinitions
                    .SelectMany(handle => metadata.GetMethodDefinition(handle).GetParameters())
                    .Where(handle => metadata.GetParameter(handle).SequenceNumber == 0)
                    .Select(handle => (EntityHandle)handle));

            var parents = metadata.CustomAttributes.Select(handle => metadata.GetCustomAttribute(handle).Parent).ToList();
            return new Dictionary<string, int>
            {
                ["return value"] = parents.Count(returnValues.Contains),
                ["interface implementation"] = parents.Count(p => p.Kind == HandleKind.InterfaceImplementation),
                ["generic constraint"] = parents.Count(p => p.Kind == HandleKind.GenericParameterConstraint)
            };
        }

        [Fact]
        public void KeepsAttributesAndRenamesTheTypesTheyName()
        {
            string outputPath = TestHelper.OutputPath;
            TestHelper.BuildAndObfuscate("AssemblyWithReturnAttributes", string.Empty,
                GetXml(outputPath, "AssemblyWithReturnAttributes"));

            var expected = CountAttributes(Path.Combine(TestHelper.InputPath, "AssemblyWithReturnAttributes.dll"));
            Assert.All(expected.Values, count => Assert.NotEqual(0, count));

            var output = Path.Combine(outputPath, "AssemblyWithReturnAttributes.dll");
            Assert.Equal(expected, CountAttributes(output));

            var assembly = Assembly.LoadFile(Path.GetFullPath(output));
            var method = assembly.GetType("TestClasses.Subject", true).GetMethod("Returns");
            var marker = Assert.Single(method.ReturnParameter.GetCustomAttributesData(),
                data => data.ConstructorArguments.Count == 1 && data.ConstructorArguments[0].ArgumentType == typeof(Type));

            // Reading the data resolves every name in the attribute against the renamed types.
            var named = marker.NamedArguments.ToList();
            var type = Assert.IsAssignableFrom<Type>(marker.ConstructorArguments[0].Value);
            Assert.Equal(assembly, type.Assembly);
            Assert.NotEqual("Target", type.Name);
            Assert.Equal(2, named.Count);
            Assert.All(named, argument =>
            {
                Assert.True(argument.TypedValue.ArgumentType.IsEnum);
                Assert.NotEqual("Mode", argument.TypedValue.ArgumentType.Name);
                Assert.Equal((byte)1, argument.TypedValue.Value);
            });
        }

        [Fact]
        public void TypeForwardersFollowRenamedTypes()
        {
            string outputPath = TestHelper.OutputPath;
            TestHelper.BuildAndObfuscate(new[] { "AssemblyForwardTarget", "AssemblyForwardFacade" },
                GetXml(outputPath, "AssemblyForwardTarget", "AssemblyForwardFacade"));

            var defined = GetTypeNames(Path.Combine(outputPath, "AssemblyForwardTarget.dll"), false);
            var forwarded = GetTypeNames(Path.Combine(outputPath, "AssemblyForwardFacade.dll"), true);

            Assert.Equal(2, forwarded.Count);
            Assert.DoesNotContain("TestClasses.Moved", forwarded);
            Assert.All(forwarded, name => Assert.Contains(name, defined));
        }

        [Fact]
        public void MixedModeAssembliesAreRejected()
        {
            TestHelper.CleanInput();
            TestHelper.BuildAssembly("AssemblyForwardTarget");

            // The tests cannot compile C++/CLI, so clear the IL-only flag of a managed assembly.
            var path = Path.Combine(TestHelper.InputPath, "AssemblyForwardTarget.dll");
            var image = File.ReadAllBytes(path);
            int flags;
            using (var pe = new PEReader(new MemoryStream(image)))
            {
                flags = pe.PEHeaders.CorHeaderStartOffset + 16;
            }

            image[flags] &= unchecked((byte)~(int)CorFlags.ILOnly);
            File.WriteAllBytes(path, image);

            var exception = Assert.Throws<Obfuscar.ObfuscarException>(() =>
                TestHelper.Obfuscate(GetXml(TestHelper.OutputPath, "AssemblyForwardTarget")));
            Assert.Contains("Mixed-mode", exception.Message);
        }

        private static List<string> GetTypeNames(string path, bool exported)
        {
            using var pe = new PEReader(File.OpenRead(path));
            var metadata = pe.GetMetadataReader();

            string Defined(TypeDefinitionHandle handle)
            {
                var type = metadata.GetTypeDefinition(handle);
                var name = metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);
                var declaring = type.GetDeclaringType();
                return declaring.IsNil ? name : Defined(declaring) + "+" + name;
            }

            string Exported(ExportedTypeHandle handle)
            {
                var type = metadata.GetExportedType(handle);
                var name = metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);
                return type.Implementation.Kind == HandleKind.ExportedType
                    ? Exported((ExportedTypeHandle)type.Implementation) + "+" + name
                    : name;
            }

            return exported
                ? metadata.ExportedTypes.Select(Exported).ToList()
                : metadata.TypeDefinitions.Select(Defined).ToList();
        }
    }
}
