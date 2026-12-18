using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace ObfuscarTests
{
    public class PublicInterfaceExplicitImplementationTests
    {
        // Regression for issue #627: with KeepPublicApi, the accessors of a public generic interface were renamed
        // because a class implements it explicitly, which broke every assembly compiled against the interface.
        [Fact]
        public void ExplicitImplementationDoesNotRenamePublicInterfaceAccessors()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "ExplicitRepro", @"
namespace Repro
{
    public interface IOwner<T> { }
    public interface IItem<TKey>
    {
        TKey Key { get; }
        IOwner<TKey> Owner { get; set; }
        event System.EventHandler Changed;
    }
    public abstract class Item : IItem<string>
    {
        string IItem<string>.Key => ""key"";
        IOwner<string> IItem<string>.Owner { get; set; }
        event System.EventHandler IItem<string>.Changed { add { } remove { } }
    }
}");

            string output = ReferenceGraphTests.Obfuscate(input, true, "ExplicitRepro");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "ExplicitRepro.dll")));
            var contract = assembly.GetType("Repro.IItem`1", true);
            var names = contract.GetMethods().Select(m => m.Name).OrderBy(n => n).ToArray();
            Assert.Equal(new[] {"add_Changed", "get_Key", "get_Owner", "remove_Changed", "set_Owner"}, names);

            // The implementation still maps to the interface.
            var item = assembly.GetType("Repro.Item", true);
            var map = item.GetInterfaceMap(contract.MakeGenericType(typeof(string)));
            Assert.Equal(5, map.TargetMethods.Length);
            Assert.All(map.TargetMethods, m => Assert.NotNull(m));
        }

        // A group of overriding methods keeps its name if one of them is public API, whichever is processed first.
        [Fact]
        public void PublicMemberKeepsTheNameOfItsWholeGroup()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "PartlyPublicRepro", @"
public interface IMutableEffect { internal object ToImmutable(); }
public sealed class DropShadowEffect : IMutableEffect { public object ToImmutable() => null; }
public class BlurEffect : IMutableEffect { public object ToImmutable() => null; }");

            string output = ReferenceGraphTests.Obfuscate(input, true, "PartlyPublicRepro");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "PartlyPublicRepro.dll")));
            Assert.NotNull(assembly.GetType("BlurEffect", true).GetMethod("ToImmutable"));
            Assert.NotNull(assembly.GetType("DropShadowEffect", true).GetMethod("ToImmutable"));
        }

        // Issue #628: the explicit implementation is skipped because private members are not hidden, the
        // interface method because it is public API, and both are one group.
        [Theory]
        [InlineData("internal")]
        [InlineData("public")]
        public void ExplicitImplementationWithoutHidingPrivateApi(string visibility)
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "HiddenExplicit", @"
public interface IMatterFile { }
public interface IClientMatters { int IndexOfMatter(IMatterFile file); }
" + visibility + @" class Client : IClientMatters { int IClientMatters.IndexOfMatter(IMatterFile file) => 1; }
public static class Factory { public static IClientMatters Create() => new Client(); }");

            string output = ReferenceGraphTests.Obfuscate(input, true, false, "HiddenExplicit");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "HiddenExplicit.dll")));
            var contract = assembly.GetType("IClientMatters", true);
            Assert.NotNull(contract.GetMethod("IndexOfMatter"));
            Assert.Equal(1, contract.GetMethod("IndexOfMatter").Invoke(
                assembly.GetType("Factory", true).GetMethod("Create").Invoke(null, null), new object[] {null}));
        }

        // The same, with the implementing class declared before the interface.
        [Fact]
        public void ExplicitImplementationDeclaredBeforeItsInterface()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "ClassFirst", @"
internal class Client : IClientMatters { int IClientMatters.IndexOfMatter(IMatterFile file) => 1; }
public interface IMatterFile { }
public interface IClientMatters { int IndexOfMatter(IMatterFile file); }
public static class Factory { public static IClientMatters Create() => new Client(); }");

            string output = ReferenceGraphTests.Obfuscate(input, true, false, "ClassFirst");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "ClassFirst.dll")));
            Assert.NotNull(assembly.GetType("IClientMatters", true).GetMethod("IndexOfMatter"));
        }

        // Property and event accessors implemented explicitly, with a generic interface.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExplicitAccessorsWithoutHidingPrivateApi(bool keepPublicApi)
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "AccessorsFirst", @"
internal sealed class Client : IClientMatters<string>
{
    int IClientMatters<string>.Count => 1;
    string IClientMatters<string>.Name { get; set; }
    event System.EventHandler IClientMatters<string>.Changed { add { } remove { } }
    int IClientMatters<string>.IndexOfMatter(string file) => 1;
}
public interface IClientMatters<T>
{
    int Count { get; }
    T Name { get; set; }
    event System.EventHandler Changed;
    int IndexOfMatter(T file);
}
public static class Factory { public static IClientMatters<string> Create() => new Client(); }");

            string output = ReferenceGraphTests.Obfuscate(input, keepPublicApi, false, "AccessorsFirst");

            var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(output, "AccessorsFirst.dll")));
            // The static class has no instance members; its name is not kept without KeepPublicApi.
            var factory = assembly.GetTypes().Single(t => t.IsAbstract && t.IsSealed);
            var contract = factory.GetMethods(BindingFlags.Public | BindingFlags.Static).Single().ReturnType.GetGenericTypeDefinition();
            if (keepPublicApi)
            {
                var names = contract.GetMethods().Select(m => m.Name).OrderBy(n => n).ToArray();
                Assert.Equal(new[] {"IndexOfMatter", "add_Changed", "get_Count", "get_Name", "remove_Changed", "set_Name"}
                    .OrderBy(n => n).ToArray(), names);
            }

            // The class still implements every member of the interface.
            var instance = factory.GetMethods(BindingFlags.Public | BindingFlags.Static).Single().Invoke(null, null);
            Assert.Equal(6, contract.GetMethods().Length);
            var map = instance.GetType().GetInterfaceMap(contract.MakeGenericType(typeof(string)));
            Assert.All(map.TargetMethods, m => Assert.NotNull(m));
        }

        // A conflict set up by the user, one member of a group skipped and the rest renamed, is still reported.
        [Fact]
        public void SkippingOneMemberOfARenamedGroupIsStillAnError()
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "Conflict", @"
public class Base { public virtual void Run() { } }
public class Derived : Base { public override void Run() { } }
public class Other : Base { public override void Run() { } }");

            string xml = $"<Obfuscator><Var name='InPath' value='{input}' /><Var name='OutPath' value='{ReferenceGraphTests.NewDirectory()}' />" +
                         "<Var name='KeepPublicApi' value='false' /><Var name='HidePrivateApi' value='true' />" +
                         $"<Module file='{Path.Combine(input, "Conflict.dll")}'><SkipMethod type='Derived' name='Run' /></Module></Obfuscator>";

            var exception = Assert.Throws<Obfuscar.ObfuscarException>(() => TestHelper.Obfuscate(xml));
            Assert.StartsWith("Inconsistent virtual method obfuscation", exception.Message);
        }
    }
}
