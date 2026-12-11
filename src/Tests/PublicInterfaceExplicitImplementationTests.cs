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
    }
}
