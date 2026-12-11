using System;
using System.IO;
using System.Reflection;
using Xunit;

namespace ObfuscarTests
{
    // Minimal reproductions of defects found by running the tool over real assemblies (robustness/README.md).
    public class CorpusRegressionTests
    {
        // The runtime binds an UnsafeAccessor method to its target by name, so the target cannot be renamed.
        [Fact]
        public void UnsafeAccessorTargetsKeepTheirNames()
        {
            if (typeof(object).Assembly.GetType("System.Runtime.CompilerServices.UnsafeAccessorAttribute") == null)
                return;

            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "Accessors", @"
using System.Runtime.CompilerServices;
public class Secret
{
    private int value = 41;
    private int Next() => value + 1;
    private string Name => ""secret"";
}
public static class Peek
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = ""value"")]
    static extern ref int Value(Secret secret);
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = ""Next"")]
    static extern int Next(Secret secret);
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = ""get_Name"")]
    static extern string Name(Secret secret);
    public static string Run() { var s = new Secret(); return Value(s) + "":"" + Next(s) + "":"" + Name(s); }
}");

            string output = ReferenceGraphTests.Obfuscate(input, true, "Accessors");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "Accessors.dll")));
            Assert.Equal("41:42:secret", assembly.GetType("Peek", true).GetMethod("Run").Invoke(null, null));
        }
    }
}
