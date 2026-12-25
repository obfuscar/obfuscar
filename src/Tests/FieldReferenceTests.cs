using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using LeXtudio.Metadata.Mutable;
using Xunit;

namespace ObfuscarTests
{
    // ILVerify, crossgen2 and NativeAOT resolve a member reference to a field by name alone, while ReuseNames
    // gives fields of different types the same name (issue #630).
    public class FieldReferenceTests
    {
        private const string Library = @"
using System.Collections.Generic;

public class Bag
{
    private readonly int scale;
    public string Label;
    public int Size;
    public Bag(int scale) { this.scale = scale; Label = ""a""; Size = scale; }
    public IEnumerable<int> Values() { for (int i = 1; i <= 3; i++) yield return i * scale; }
    public static int First() => Later.Number + Later.Text.Length;
}

public class Later
{
    internal static string Text = ""abc"";
    internal static int Number = 4;
}
";

        private const string GenericLibrary = @"
using System.Collections.Generic;

public class Bag<T>
{
    private readonly int count;
    private readonly T value;
    private readonly string text;
    public Bag(int count, T value, string text) { this.count = count; this.value = value; this.text = text; }
    public IEnumerable<T> Values() { for (int i = 0; i < count + text.Length; i++) yield return value; }
}
";

        [Fact]
        public void FieldsOfTheSameModuleAreAccessedByDefinition()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "FieldRefs", Library);

            string output = ReferenceGraphTests.Obfuscate(input, "FieldRefs");

            using var pe = new PEReader(File.OpenRead(Path.Combine(output, "FieldRefs.dll")));
            var reader = pe.GetMetadataReader();
            Assert.Empty(FieldReferences(reader));
            // Without a generic type or a second assembly the names are still reused.
            Assert.Contains(reader.TypeDefinitions, type => HasDuplicateFieldNames(reader, type));
        }

        [Fact]
        public void FieldsOfGenericTypesHaveUniqueNames()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "GenericFieldRefs", GenericLibrary);

            string output = ReferenceGraphTests.Obfuscate(input, "GenericFieldRefs");

            using var pe = new PEReader(File.OpenRead(Path.Combine(output, "GenericFieldRefs.dll")));
            var reader = pe.GetMetadataReader();
            Assert.NotEmpty(FieldReferences(reader));
            Assert.DoesNotContain(reader.TypeDefinitions, type => HasDuplicateFieldNames(reader, type));
        }

        [Fact]
        public void FieldsUsedByAnotherAssemblyHaveUniqueNames()
        {
            string input = ReferenceGraphTests.NewDirectory();
            string library = ReferenceGraphTests.Compile(input, "SharedFields", Library);
            ReferenceGraphTests.Compile(input, "SharedFieldsUser",
                "public class User { public static int Run() { var bag = new Bag(2); return bag.Size + bag.Label.Length; } }",
                library);

            string output = ReferenceGraphTests.Obfuscate(input, "SharedFields", "SharedFieldsUser");

            using var pe = new PEReader(File.OpenRead(Path.Combine(output, "SharedFields.dll")));
            var reader = pe.GetMetadataReader();
            Assert.DoesNotContain(reader.TypeDefinitions, type => HasDuplicateFieldNames(reader, type));

            using var userPe = new PEReader(File.OpenRead(Path.Combine(output, "SharedFieldsUser.dll")));
            var user = userPe.GetMetadataReader();
            var used = FieldReferences(user).Select(field => user.GetString(field.Name)).ToList();
            Assert.Equal(2, used.Distinct().Count());
            var defined = reader.FieldDefinitions.Select(field => reader.GetString(reader.GetFieldDefinition(field).Name));
            Assert.Empty(used.Except(defined));
        }

        // The input can have such names already, for example when it was obfuscated before.
        [Fact]
        public void FieldsOfAGenericTypeWithEqualNamesStayApart()
        {
            string source = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(source, "EqualFieldNames", GenericLibrary +
                "public class Entry { public static int Run() { int n = 0; foreach (var s in new Bag<string>(1, \"xyz\", \"ab\").Values()) n += s.Length; return n; } }");
            string input = ReferenceGraphTests.NewDirectory();
            string path = Path.Combine(input, "EqualFieldNames.dll");
            using (var assembly = MutableAssemblyDefinition.ReadAssembly(Path.Combine(source, "EqualFieldNames.dll")))
            {
                var bag = assembly.MainModule.Types.Single(type => type.Name == "Bag`1");
                foreach (var type in bag.NestedTypes.Append(bag))
                {
                    foreach (var field in type.Methods.Where(method => method.Body != null)
                        .SelectMany(method => method.Body.Instructions).Select(i => i.Operand).OfType<MutableFieldReference>())
                    {
                        if (field.Name is "count" or "value" or "text")
                            field.Name = "same";
                    }
                }

                foreach (var field in bag.Fields)
                    field.Name = "same";
                assembly.Write(path);
            }

            string output = ReferenceGraphTests.Obfuscate(input, true, "EqualFieldNames");

            Assert.Equal(9, Run(path));
            Assert.Equal(9, Run(Path.Combine(output, "EqualFieldNames.dll")));
        }

        private static int Run(string path) =>
            (int)Assembly.Load(File.ReadAllBytes(path)).GetType("Entry").GetMethod("Run").Invoke(null, null);

        private static List<MemberReference> FieldReferences(MetadataReader reader) => reader.MemberReferences
            .Select(reader.GetMemberReference)
            .Where(member => member.GetKind() == MemberReferenceKind.Field)
            .ToList();

        private static bool HasDuplicateFieldNames(MetadataReader reader, TypeDefinitionHandle type)
        {
            var names = reader.GetTypeDefinition(type).GetFields()
                .Select(field => reader.GetString(reader.GetFieldDefinition(field).Name)).ToList();
            return names.Distinct().Count() != names.Count;
        }
    }
}
