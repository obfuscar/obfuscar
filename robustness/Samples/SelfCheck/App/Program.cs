using System; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks; using System.Reflection; using Lib;
int fails = 0, total = 0;
void Eq(string n, Func<object> f, object exp) { total++; try { var a = f(); if (!Equals(a, exp)) { fails++; Console.WriteLine($"FAIL {n}: got {a} want {exp}"); } } catch (Exception e) { fails++; var x = e.InnerException ?? e; Console.WriteLine($"FAIL {n}: {x.GetType().Name}: {x.Message.Split('\n')[0]}"); } }
Eq("nest3", () => ((Outer.L1.L2.L3Base)new Outer.L3()).V(), 3);
Eq("gennest", () => ((Outer.Gen<string>.Inner<int>)new Outer.Gen<string>.Impl()).F("a", 1), "a1");
Eq("genvirt", () => ((Outer.Gen<string>.Inner<int>)new Outer.Gen<string>.Impl()).G(1.0), 2);
Eq("genstatic", () => { Outer.Gen<int>.Count = 4; var g = new Outer.Gen<int> { Value = 3 }; return Outer.Gen<int>.Count + g.Value; }, 7);
Eq("iface", () => { Outer.INested<object> h = new Holder(); h.Set("q"); h.Prop = 2; int c = 0; h.Ev += () => c++; ((Holder)h).Fire(); return "" + h.Get() + h.Prop + c; }, "q21");
Eq("dim", () => ((IShape)new Shape()).Def(), "def:inherited");
Eq("appdim", () => ((IShape)new AppShape()).Def(), "def:app");
Eq("sabs", () => Make<Num>(5), 15);
Eq("appsabs", () => Make<AppNum>(5), 16);
Eq("cov", () => ((Animal)new Puppy()).Self().GetType() == typeof(Puppy), true);
Eq("over", () => { Animal a = new Puppy(); return a.Over(1) + a.Over("") + a.Over(new List<int>()) + a.Over(new List<string>()) + new Puppy().Over(1) + a.Say(1); }, "DintDgenDliDlsPintd5");
Eq("appover", () => { Animal a = new Cat(); return a.Over(1) + a.Over("") + a.Over(new List<int>()) + a.Over(new List<string>()) + a.Self().Say(2); }, "CintDgenCliDlsc");
Eq("attr", () => { var t = typeof(Tagged).GetCustomAttributes<TagAttribute>().ToArray(); var a = t.First(x => x.More != null && x.More.Length > 0); var b = t.First(x => x != a);
  return a.T == typeof(Outer.Gen<Outer.L3>.Impl) && a.More[0] == typeof(Outer.L1.L2[]) && a.More[1] == typeof(Outer.Gen<>.Inner<>) && (Color)a.Colors[0] == Color.Green && b.T == typeof(Dictionary<Outer.L3, List<Puppy[]>>) && (Type)((object[])b.O)[0] == typeof(Dog); }, true);
Eq("genattr", () => typeof(Tagged).GetCustomAttribute<GA<Color>>().V == Color.Green && typeof(Tagged).GetCustomAttribute<GB<Type>>().V == typeof(Outer.L3), true);
Eq("appattr", () => typeof(AppTagged).GetCustomAttribute<TagAttribute>().T == typeof(Outer.Gen<AppNum>.Impl), true);
Eq("ex", () => { try { throw new MyEx<Outer.L3> { Data2 = new Outer.L3() }; } catch (MyEx<Outer.L3> e) when (e.Data2.V() == 3) { return "ok"; } }, "ok");
Eq("rec", () => { var d = new Der(1, "b", Color.Green); var e = d with { A = 2 }; Rec r = e; return r.A == 2 && d != e && d == d with { } && new RS<Rec>(r).V.B == "b"; }, true);
Eq("refs", () => { Span<int> s = stackalloc int[1]; using (new RefS { S = s }) { } return s[0]; }, 1);
Eq("tree", () => { var t = new Tree<int>(); foreach (var i in new[] { 3, 1, 2 }) t.Add(i); return string.Join("", t); }, "123");
Eq("hidden", () => Hidden.Id(new AppHidden()).H() + new AppHidden().field, 7);
Eq("async", () => Algo.Async("abc").Result, 3);
Eq("stream", () => Count().Result, 2);
Eq("grid", () => Algo.Grid(new Outer.L3())[1, 1].V(), 3);
Eq("ptr", () => Algo.Ptr(), 16);
Eq("coll", () => { IEnumerable<Color> a = [Color.Red, Color.Green]; IReadOnlyList<Color> b = [.. a, Color.Red]; IList<int> c = [1]; return b.Count + c[0] + a.Count(); }, 6);
Eq("anon", () => new[] { new { A = 1, B = "x" } }.GroupBy(x => x.B).Select(g => new { g.Key, S = g.Sum(y => y.A) }).First().S, 1);
Eq("sw", () => "Green" switch { "Red" => 0, "Green" => 1, "a" => 2, "b" => 3, "c" => 4, "d" => 5, "e" => 6, _ => 7 }, 1);
Eq("enumstr", () => (int)new Der(1, "", Color.Green).C, 200);
Console.WriteLine($"SUMMARY {total - fails}/{total}");
static async Task<int> Count() { int n = 0; await foreach (var x in Algo.Stream(1)) n++; return n; }
static int Make<T>(int x) where T : IStatic<T> => T.Make(x).X + T.Twice(x);
struct AppNum : IStatic<AppNum> { public int X { get; set; } public static AppNum Make(int x) => new AppNum { X = x + 1 }; }
class AppShape : IShape { public string Name() => "app"; }
class Cat : Animal { public override Animal Self() => this; public override string Say<T>(T t) => "c"; public override string Over(int x) => "Cint"; public override string Over<T>(T x) => "Dgen"; public override string Over(List<int> x) => "Cli"; public override string Over(List<string> x) => "Dls"; }
class AppHidden : Hidden { protected internal override int H() => 2; }
[Tag(typeof(Outer.Gen<AppNum>.Impl))] class AppTagged {}
