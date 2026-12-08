using System; using System.Collections; using System.Collections.Generic; using System.Threading.Tasks;
namespace Lib {
public class Outer {
  public class L1 { public class L2 { public abstract class L3Base { public abstract int V(); } } }
  public class L3 : L1.L2.L3Base { public override int V() => 3; }
  public class Gen<T> {
    public abstract class Inner<U> { public abstract string F(T t, U u); public virtual int G<V>(V v) => 1; }
    public class Impl : Inner<int> { public override string F(T t, int u) => "" + t + u; public override int G<V>(V v) => 2; }
    public static int Count; public T Value;
  }
  public interface INested<T> { T Get(); void Set<U>(U u); int Prop { get; set; } event Action Ev; }
}
public class Holder : Outer.INested<object> {
  public object last; public object Get() => last; public void Set<U>(U u) => last = u;
  int Outer.INested<object>.Prop { get; set; } public event Action Ev; public void Fire() => Ev?.Invoke();
}
public interface IShape { string Name(); string Def() => "def:" + Name(); }
public interface IStatic<TSelf> where TSelf : IStatic<TSelf> { static abstract TSelf Make(int x); static virtual int Twice(int x) => x * 2; int X { get; } }
public struct Num : IStatic<Num> { public int X { get; set; } public static Num Make(int x) => new Num { X = x }; }
public class BaseImpl { public string Name() => "inherited"; }
public class Shape : BaseImpl, IShape { }
public abstract class Animal { public abstract Animal Self(); public virtual string Say<T>(T t) => "a"; public virtual string Over(int x) => "int"; public virtual string Over<T>(T x) => "gen"; public virtual string Over(List<int> x) => "li"; public virtual string Over(List<string> x) => "ls"; }
public class Dog : Animal { public override Dog Self() => this; public override string Say<T>(T t) => "d" + typeof(T).Name.Length; public override string Over(int x) => "Dint"; public override string Over<T>(T x) => "Dgen"; public override string Over(List<int> x) => "Dli"; public override string Over(List<string> x) => "Dls"; }
public class Puppy : Dog { public new virtual string Over(int x) => "Pint"; public override Puppy Self() => this; }
public enum Color : byte { Red, Green = 200 }
public enum Big : long { A = long.MaxValue }
[AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
public class TagAttribute : Attribute { public Type T; public object O { get; set; } public Color[] Colors; public TagAttribute() {} public TagAttribute(Type t, object o = null, params Type[] more) { T = t; O = o; More = more; } public Type[] More; }
public class GA<T> : Attribute { public T V; public GA() {} public GA(T v) { V = v; } }
[Tag(typeof(Outer.Gen<Outer.L3>.Impl), Color.Green, typeof(Outer.L1.L2[]), typeof(Outer.Gen<>.Inner<>), Colors = new[] { Color.Green }, O = Big.A)]
[Tag(T = typeof(Dictionary<Outer.L3, List<Puppy[]>>), O = new object[] { typeof(Dog), Color.Red, "s", null })]
[GA<Color>(Color.Green)] [GB<Type>(typeof(Outer.L3))]
public class Tagged {}
public class GB<T> : Attribute { public T V; public GB(T v) { V = v; } }
public class MyEx<T> : Exception { public T Data2; }
public record Rec(int A, string B); public record struct RS<T>(T V); public record Der(int A, string B, Color C) : Rec(A, B);
public ref struct RefS { public Span<int> S; public void Dispose() { S[0]++; } }
public class Tree<T> : IEnumerable<T> where T : IComparable<T> {
  class Node { public T V; public Node L, R; } Node root;
  public void Add(T v) { ref Node n = ref root; while (n != null) n = ref (v.CompareTo(n.V) < 0 ? ref n.L : ref n.R); n = new Node { V = v }; }
  IEnumerable<T> Walk(Node n) { if (n == null) yield break; foreach (var x in Walk(n.L)) yield return x; yield return n.V; foreach (var x in Walk(n.R)) yield return x; }
  public IEnumerator<T> GetEnumerator() => Walk(root).GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
internal class Hidden { internal protected virtual int H() => 1; internal int field = 5; internal static T Id<T>(T t) where T : Hidden => t; }
public class Algo {
  public static async Task<int> Async<T>(T t) { await Task.Yield(); Func<T, int> f = x => x.ToString().Length; int Local<U>(U u) => f(t) + u.GetHashCode() * 0; return Local(t); }
  public static async IAsyncEnumerable<T> Stream<T>(T t) { await Task.Yield(); yield return t; yield return t; }
  public static T[,] Grid<T>(T v) { var g = new T[2, 2]; g[1, 1] = v; ref T r = ref g[1, 1]; return g; }
  public static unsafe int Ptr() { delegate*<int, int> p = &Sq; int* s = stackalloc int[3]; s[2] = p(4); return s[2]; } static int Sq(int x) => x * x;
}
}
