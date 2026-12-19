using System;
using System.IO;
using System.Linq;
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

        // Issue #629 (3.0.3): ldtoken of a field of a generic instance, as the compiler emits for a lambda over
        // IQueryable which captures a variable, was written as a nil token, so the method failed to JIT with
        // BadImageFormatException.
        [Fact]
        public void LdtokenOfFieldOfGenericInstanceStillRuns()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "Queryable629", @"
using System.Collections.Generic;
using System.Linq;
public enum PacketStatus { None, Available, Done }
public interface IPacket { PacketStatus Status { get; } }
public class Packet : IPacket { public PacketStatus Status { get; set; } }
public static class FrameFiltering
{
    public static IQueryable<TPacket> WhereStatusIs<TPacket>(this IQueryable<TPacket> This, IEnumerable<PacketStatus> Values)
        where TPacket : class, IPacket
        => This.Where(x => Values.Contains(x.Status));

    public static IQueryable<TPacket> WhereStatusIsAvailable<TPacket>(this IQueryable<TPacket> This)
        where TPacket : class, IPacket
        => This.WhereStatusIs(new[] { PacketStatus.Available });

    public static int Count() => new List<Packet> { new Packet { Status = PacketStatus.Available }, new Packet() }
        .AsQueryable().WhereStatusIsAvailable().Count();
}", typeof(System.Linq.Queryable).Assembly.Location, typeof(System.Linq.Enumerable).Assembly.Location, typeof(System.Linq.Expressions.Expression).Assembly.Location, typeof(System.Collections.Generic.List<>).Assembly.Location, System.Reflection.Assembly.Load("System.Runtime").Location);

            string output = ReferenceGraphTests.Obfuscate(input, true, "Queryable629");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "Queryable629.dll")));
            var method = assembly.GetTypes().Single(t => t.IsAbstract && t.IsSealed).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.GetParameters().Length == 0);
            Assert.Equal(1, method.Invoke(null, null));
        }

        // MongoDB.Bson: SerializerBase<T> implements IBsonSerializer explicitly next to its own Serialize(T). With
        // T = object the two coincide, so they must not receive the same name.
        [Fact]
        public void ExplicitImplementationNextToGenericMethodOfTheSameArity()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "ExplicitNextToGeneric", @"
public interface ISerializer { object Deserialize(string context); void Serialize(string context, object value); }
public abstract class SerializerBase<T> : ISerializer
{
    public abstract T Deserialize(string context);
    object ISerializer.Deserialize(string context) => Deserialize(context);
    public virtual void Serialize(string context, T value) { }
    void ISerializer.Serialize(string context, object value) => Serialize(context, (T)value);
}
public abstract class ClassSerializerBase<T> : SerializerBase<T> where T : class { }
public class ObjectSerializer : ClassSerializerBase<object>
{
    public override object Deserialize(string context) => context;
    public override void Serialize(string context, object value) { }
}");

            string output = ReferenceGraphTests.Obfuscate(input, "ExplicitNextToGeneric");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "ExplicitNextToGeneric.dll")));
            try
            {
                foreach (var type in assembly.GetTypes())
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            }
            catch (ReflectionTypeLoadException e)
            {
                Assert.Fail(string.Join(" | ", e.LoaderExceptions.Select(x => x.Message)));
            }
        }

        // RoslynPad.Roslyn: the runtime lifts access checks for the assemblies listed by this attribute, which it
        // finds by name, so the attribute cannot be renamed.
        [Fact]
        public void IgnoresAccessChecksToAttributeKeepsItsName()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "IgnoresAccess", @"
using System;
[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(""Other"")]
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class IgnoresAccessChecksToAttribute : Attribute
    {
        public IgnoresAccessChecksToAttribute(string assemblyName) { }
    }
}
public class Holder { }");

            string output = ReferenceGraphTests.Obfuscate(input, "IgnoresAccess");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "IgnoresAccess.dll")));
            Assert.Contains(assembly.GetTypes(), t => t.FullName == "System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute");
        }
    }
}
