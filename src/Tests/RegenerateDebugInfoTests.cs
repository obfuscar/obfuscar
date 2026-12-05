using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace ObfuscarTests
{
    public class RegenerateDebugInfoTests
    {
        private static string Obfuscate(string extraVars, out string outputPath)
        {
            outputPath = TestHelper.OutputPath;
            string xml = string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='RegenerateDebugInfo' value='true' />" +
                @"{3}" +
                @"<Module file='$(InPath){2}AssemblyWithDebugInfo.dll' />" +
                @"</Obfuscator>", TestHelper.InputPath, outputPath, Path.DirectorySeparatorChar, extraVars);

            TestHelper.BuildAndObfuscate("AssemblyWithDebugInfo", string.Empty, xml, hideStrings: true, emitPdb: true);
            return Path.Combine(outputPath, "AssemblyWithDebugInfo.dll");
        }

        private static (int SequencePoints, int Variables) Count(string dll, string pdb)
        {
            using var peStream = File.OpenRead(dll);
            using var pe = new PEReader(peStream);
            var md = pe.GetMetadataReader();
            using var pdbStream = File.OpenRead(pdb);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            var reader = provider.GetMetadataReader();

            int points = 0;
            foreach (var handle in md.MethodDefinitions)
            {
                var info = reader.GetMethodDebugInformation(handle.ToDebugInformationHandle());
                points += info.GetSequencePoints().Count(sp => !sp.IsHidden);
            }

            return (points, reader.LocalVariables.Count);
        }

        [Fact]
        public void WritesPdbWithSameSequencePointsAsInput()
        {
            string dll = Obfuscate(string.Empty, out string outputPath);
            string pdb = Path.ChangeExtension(dll, "pdb");

            Assert.True(File.Exists(pdb), "obfuscated PDB was not written");

            var input = Count(
                Path.Combine(TestHelper.InputPath, "AssemblyWithDebugInfo.dll"),
                Path.Combine(TestHelper.InputPath, "AssemblyWithDebugInfo.pdb"));
            var output = Count(dll, pdb);

            Assert.True(input.SequencePoints > 0);
            // String hiding replaces ldstr instructions; their sequence points must survive.
            Assert.Equal(input.SequencePoints, output.SequencePoints);
        }

        [Fact]
        public void PdbMatchesObfuscatedImage()
        {
            string dll = Obfuscate(string.Empty, out _);

            using var peStream = File.OpenRead(dll);
            using var pe = new PEReader(peStream);
            Assert.True(pe.TryOpenAssociatedPortablePdb(dll, p => File.Exists(p) ? File.OpenRead(p) : null, out var provider, out _));
            provider.Dispose();
        }

        [Fact]
        public void LocalNamesAreHiddenByDefault()
        {
            string dll = Obfuscate(string.Empty, out _);
            Assert.Equal(0, Count(dll, Path.ChangeExtension(dll, "pdb")).Variables);
        }


        private static string ObfuscateWithFormat(bool nativePdb, out string outputPath)
        {
            outputPath = TestHelper.OutputPath;
            string xml = string.Format(
                @"<?xml version='1.0'?>" +
                @"<Obfuscator>" +
                @"<Var name='InPath' value='{0}' />" +
                @"<Var name='OutPath' value='{1}' />" +
                @"<Var name='RegenerateDebugInfo' value='true' />" +
                @"<Var name='KeepLocalNamesInDebugInfo' value='true' />" +
                @"<Module file='$(InPath){2}AssemblyWithDebugInfo.dll' />" +
                @"</Obfuscator>", TestHelper.InputPath, outputPath, Path.DirectorySeparatorChar);

            TestHelper.BuildAndObfuscate("AssemblyWithDebugInfo", string.Empty, xml, hideStrings: true, emitPdb: true, nativePdb: nativePdb);
            return Path.Combine(outputPath, "AssemblyWithDebugInfo.dll");
        }

        /// <summary>Everything a debugger needs from the PDB, keyed by method RID.</summary>
        private static System.Collections.Generic.List<string> Dump(string dll)
        {
            string pdb = Path.ChangeExtension(dll, "pdb");
            using var peStream = File.OpenRead(dll);
            using var pe = new PEReader(peStream);
            var md = pe.GetMetadataReader();
            using var pdbStream = File.OpenRead(pdb);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            var reader = provider.GetMetadataReader();

            var lines = new System.Collections.Generic.List<string>();
            foreach (var handle in md.MethodDefinitions)
            {
                var info = reader.GetMethodDebugInformation(handle.ToDebugInformationHandle());
                foreach (var sp in info.GetSequencePoints())
                {
                    lines.Add($"{System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber(handle)} sp {sp.Offset} {sp.IsHidden} {sp.StartLine},{sp.StartColumn}-{sp.EndLine},{sp.EndColumn} {Path.GetFileName(reader.GetString(reader.GetDocument(sp.Document).Name))}");
                }

                foreach (var scopeHandle in reader.GetLocalScopes(handle))
                {
                    var scope = reader.GetLocalScope(scopeHandle);
                    var names = scope.GetLocalVariables()
                        .Select(v => reader.GetLocalVariable(v))
                        .Select(v => $"{v.Index}:{reader.GetString(v.Name)}")
                        .OrderBy(s => s, System.StringComparer.Ordinal);
                    lines.Add($"{System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber(handle)} scope {scope.StartOffset}+{scope.Length} [{string.Join(",", names)}]");
                }
            }

            return lines;
        }

        [Fact]
        public void NativePdbInputProducesSameDebugInfoAsPortableInput()
        {
            string portable = ObfuscateWithFormat(false, out _);
            var expected = Dump(portable);

            string native = ObfuscateWithFormat(true, out _);
            var actual = Dump(native);

            Assert.Contains(expected, l => l.Contains(" sp "));
            Assert.Contains(expected, l => l.Contains(" scope "));
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void LocalNamesCanBeKept()
        {
            string dll = Obfuscate("<Var name='KeepLocalNamesInDebugInfo' value='true' />", out _);
            Assert.True(Count(dll, Path.ChangeExtension(dll, "pdb")).Variables > 0);
        }
    }
}
