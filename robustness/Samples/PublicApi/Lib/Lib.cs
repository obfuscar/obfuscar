// Public API shapes next to explicit interface implementations. Every public and protected member must keep its
// name and signature when KeepPublicApi is set. One namespace for each scenario.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace S01_ExplicitGeneric
{
    public interface IOwner<T> { }
    public interface IItem<TKey> { TKey Key { get; } IOwner<TKey> Owner { get; set; } event EventHandler Changed; void Touch<TArg>(TArg arg); }
    public abstract class Item : IItem<string>
    {
        string IItem<string>.Key => "k";
        IOwner<string> IItem<string>.Owner { get; set; }
        event EventHandler IItem<string>.Changed { add { } remove { } }
        void IItem<string>.Touch<TArg>(TArg arg) { }
    }
}

namespace S02_ExplicitInInternalClass
{
    public interface IContract { void Run(); int Value { get; } }
    internal class Hidden : IContract { void IContract.Run() { } int IContract.Value => 1; }
    internal class HiddenImplicit : IContract { public void Run() { } public int Value => 1; }
    public static class Factory { public static IContract Create() => new Hidden(); public static IContract CreateImplicit() => new HiddenImplicit(); }
}

namespace S03_InterfaceInheritance
{
    public interface IBase { void Base(); string Name { get; } }
    public interface IChild : IBase { void Child(); }
    public class Both : IChild { void IBase.Base() { } string IBase.Name => "x"; void IChild.Child() { } }
    public class Mixed : IChild { public void Base() { } string IBase.Name => "x"; public void Child() { } }
}

namespace S04_SameNameTwoInterfaces
{
    public interface IA { void Do(); int P { get; } }
    public interface IB { void Do(); int P { get; } }
    public class Twice : IA, IB { void IA.Do() { } void IB.Do() { } int IA.P => 1; int IB.P => 2; public void Do() { } public int P => 3; }
    public class OneExplicit : IA, IB { void IA.Do() { } public void Do() { } int IA.P => 1; public int P => 2; }
}

namespace S05_ProtectedVirtual
{
    public abstract class Base { protected abstract void Hook(); protected virtual int Count => 1; public void Run() => Hook(); }
    internal class InternalDerived : Base { protected override void Hook() { } protected override int Count => 2; }
    public class PublicDerived : Base { protected override void Hook() { } protected override int Count => 3; }
    public class Reoverride : PublicDerived { protected override void Hook() { } }
}

namespace S06_ExternalVirtuals
{
    public class Sample : IDisposable, IEnumerable<int>, IComparable<Sample>, IEquatable<Sample>
    {
        public override string ToString() => "";
        public override bool Equals(object o) => false;
        public override int GetHashCode() => 0;
        public void Dispose() { }
        IEnumerator<int> IEnumerable<int>.GetEnumerator() => null;
        IEnumerator IEnumerable.GetEnumerator() => null;
        public int CompareTo(Sample other) => 0;
        public bool Equals(Sample other) => false;
    }
    public class Explicit : IDisposable, IComparable<Explicit>, IEquatable<Explicit> { void IDisposable.Dispose() { } int IComparable<Explicit>.CompareTo(Explicit o) => 0; bool IEquatable<Explicit>.Equals(Explicit o) => false; }
}

namespace S07_GenericBase
{
    public abstract class Base<T> { protected abstract T Get(); public abstract void Put(T value); public virtual T Echo(T value) => value; }
    public class OfInt : Base<int> { protected override int Get() => 0; public override void Put(int value) { } public override int Echo(int value) => value; }
    public class OfString : Base<string> { protected override string Get() => ""; public override void Put(string value) { } }
    public class OfList<TItem> : Base<List<TItem>> { protected override List<TItem> Get() => null; public override void Put(List<TItem> value) { } }
    public interface IStore<TKey, TValue> { TValue Read(TKey key); void Write(TKey key, TValue value); }
    public class IntStore : IStore<int, string> { public string Read(int key) => ""; public void Write(int key, string value) { } }
    public class ExplicitStore<T> : IStore<T, T> { T IStore<T, T>.Read(T key) => key; void IStore<T, T>.Write(T key, T value) { } }
    public class SwappedStore<A, B> : IStore<B, A> { B dummy; A IStore<B, A>.Read(B key) => default; void IStore<B, A>.Write(B key, A value) { } }
}

namespace S08_MixedExplicitImplicit
{
    public interface IWork { void Do(); }
    public class Explicit : IWork { void IWork.Do() { } }
    public class Implicit : IWork { public void Do() { } }
    public class Derived : Implicit { }
    public class Reimplemented : Implicit, IWork { void IWork.Do() { } public new void Do() { } }
}

namespace S09_GenericMethods
{
    public interface IConverter { T Convert<T>(object value); IEnumerable<T> Many<T>(params object[] values); }
    public class GenericOwner<TOwner> : IConverter { T IConverter.Convert<T>(object value) => default; IEnumerable<T> IConverter.Many<T>(params object[] values) => null; }
    public class Plain : IConverter { public T Convert<T>(object value) => default; public IEnumerable<T> Many<T>(params object[] values) => null; }
}

namespace S10_StaticAbstract
{
    public interface IParse<TSelf> where TSelf : IParse<TSelf> { static abstract TSelf Parse(string s); static abstract TSelf operator +(TSelf a, TSelf b); static virtual int Default => 0; }
    public struct Number : IParse<Number> { public static Number Parse(string s) => default; public static Number operator +(Number a, Number b) => a; }
    public struct ExplicitNumber : IParse<ExplicitNumber> { static ExplicitNumber IParse<ExplicitNumber>.Parse(string s) => default; static ExplicitNumber IParse<ExplicitNumber>.operator +(ExplicitNumber a, ExplicitNumber b) => a; }
}

namespace S11_DefaultInterfaceMethods
{
    public interface IGreeter { string Hello() => "hello"; string Name { get => "n"; } void Close() { } }
    public class Plain : IGreeter { }
    public class Overriding : IGreeter { string IGreeter.Hello() => "x"; string IGreeter.Name => "y"; }
    public class Implicit : IGreeter { public string Hello() => "x"; public void Close() { } }
}

namespace S12_Indexers
{
    public interface IList2 { int this[int i] { get; set; } string this[string key] { get; } }
    public class Explicit : IList2 { int IList2.this[int i] { get => 0; set { } } string IList2.this[string key] => ""; }
    public class Implicit : IList2 { public int this[int i] { get => 0; set { } } public string this[string key] => ""; }
    public class Named { [IndexerName("Slot")] public int this[int i] => 0; }
}

namespace S13_Nested
{
    public class Outer
    {
        public interface IInner { void Go(); }
        public class Impl : IInner { void IInner.Go() { } }
        protected class Hidden { public void Call() { } }
        internal class Internal : IInner { public void Go() { } }
        public enum Kind { One, Two }
        public delegate void Callback(int x);
        protected internal virtual void Hook() { }
        private protected virtual void Secret() { }
    }
    public class DerivedOuter : Outer { protected internal override void Hook() { } }
}

namespace S14_PublicFromInternalBase
{
    internal class InternalBase { public virtual void Inherited() { } public int Field; public string Property { get; set; } public event EventHandler Raised; protected virtual void Prot() { } }
    internal interface IInternal { void Method(); int Prop { get; } }
    public class ImplementsInternal : IInternal { public void Method() { } public int Prop => 0; }
    public class ExplicitInternal : IInternal { void IInternal.Method() { } int IInternal.Prop => 0; public void Method() { } }
}

namespace S15_CovariantReturns
{
    public class Animal { public virtual Animal Clone() => this; public virtual object Get() => null; }
    public class Dog : Animal { public override Dog Clone() => this; public override string Get() => ""; }
}

namespace S16_Records
{
    public record Person(string Name, int Age);
    public record Student(string Name, int Age, string School) : Person(Name, Age);
    public sealed record Sealed(int X);
    public record struct Point(int X, int Y);
    public readonly record struct ReadOnlyPoint(int X, int Y);
    public record WithInterface(int X) : IComparable<WithInterface> { public int CompareTo(WithInterface other) => 0; }
}

namespace S17_Attributes
{
    [AttributeUsage(AttributeTargets.All)]
    public class TagAttribute : Attribute { public TagAttribute(string name) { Name = name; } public string Name { get; } public int Order { get; set; } public Type Target; public string[] Values { get; set; } }
    [Tag("a", Order = 1, Target = typeof(List<int>), Values = new[] { "x" })]
    public class Tagged { [Tag("m")] public void Method([Tag("p")] int p) { } }
    public interface ITagged { [Tag("i", Order = 2)] int Value { get; } }
    public class ExplicitTagged : ITagged { [Tag("e")] int ITagged.Value => 0; }
}

namespace S18_Extensions
{
    public static class Extensions
    {
        public static T First<T>(this IEnumerable<T> source) => default;
        public static void Run<T>(this T value, Action<T> action) { }
        extension(string s) { public int Twice => s.Length * 2; public string Shout() => s; }
        extension<T>(IEnumerable<T> source) { public bool None => false; }
    }
}

namespace S19_AsyncAndIterators
{
    public interface IWorker { Task RunAsync(); ValueTask<int> CountAsync(); IAsyncEnumerable<int> StreamAsync(); IEnumerable<int> Items(); }
    public class Worker : IWorker
    {
        public async Task RunAsync() { await Task.Yield(); }
        public async ValueTask<int> CountAsync() { await Task.Yield(); return 1; }
        public async IAsyncEnumerable<int> StreamAsync() { await Task.Yield(); yield return 1; }
        public IEnumerable<int> Items() { yield return 1; }
    }
    public class ExplicitWorker : IWorker
    {
        async Task IWorker.RunAsync() { await Task.Yield(); }
        async ValueTask<int> IWorker.CountAsync() { await Task.Yield(); return 1; }
        async IAsyncEnumerable<int> IWorker.StreamAsync() { await Task.Yield(); yield return 1; }
        IEnumerable<int> IWorker.Items() { yield return 1; }
    }
}

namespace S20_StructsAndOperators
{
    public readonly struct Money : IEquatable<Money>, IComparable<Money>, IFormattable
    {
        public readonly decimal Amount;
        public Money(decimal amount) { Amount = amount; }
        public bool Equals(Money other) => true;
        int IComparable<Money>.CompareTo(Money other) => 0;
        string IFormattable.ToString(string format, IFormatProvider provider) => "";
        public static Money operator +(Money a, Money b) => a;
        public static implicit operator decimal(Money m) => m.Amount;
        public static explicit operator Money(decimal d) => new Money(d);
    }
    public ref struct Span2 { public int Length; public int Get(int i) => Length; }
}

namespace S21_ReImplementation
{
    public interface IBase { void M(); }
    public class A : IBase { public void M() { } }
    public class B : A, IBase { void IBase.M() { } }
    public class C : B, IBase { public new void M() { } }
    public abstract class D : IBase { public abstract void M(); }
    public class E : D { public override void M() { } }
}

namespace S22_AbstractExplicit
{
    public interface IShape { double Area { get; } string Describe(); }
    public abstract class Shape : IShape { public abstract double Area { get; } string IShape.Describe() => "shape"; public virtual string Describe() => "x"; }
    public class Circle : Shape { public override double Area => 1; public override string Describe() => "circle"; }
}

namespace S23_PropertyShapes
{
    public interface IReadOnly { int Value { get; } }
    public interface IReadWrite { int Value { get; set; } }
    public class Wide : IReadOnly, IReadWrite { int IReadOnly.Value => 1; int IReadWrite.Value { get; set; } }
    public class Narrow : IReadOnly { public int Value { get; set; } }
    public class InitOnly : IReadOnly { public int Value { get; init; } }
    public interface IWithInit { int Value { get; init; } }
    public class ExplicitInit : IWithInit { int IWithInit.Value { get; init; } }
}

namespace S24_GenericConstraintsAndVariance
{
    public interface IProducer<out T> { T Produce(); }
    public interface IConsumer<in T> { void Consume(T value); }
    public class Both<T> : IProducer<T>, IConsumer<T> where T : class { T IProducer<T>.Produce() => null; void IConsumer<T>.Consume(T value) { } }
    public class Open<T> : IProducer<IEnumerable<T>> { IEnumerable<T> IProducer<IEnumerable<T>>.Produce() => null; }
    public interface IVisitor<TResult> { TResult Visit<TNode>(TNode node) where TNode : class, IComparable<TNode>; }
    public class Visitor : IVisitor<string> { string IVisitor<string>.Visit<TNode>(TNode node) => ""; }
}

namespace S25_CommonFrameworkShapes
{
    public class Collection<T> : IList<T>, IReadOnlyList<T>
    {
        public T this[int index] { get => default; set { } }
        public int Count => 0;
        public bool IsReadOnly => false;
        public void Add(T item) { }
        public void Clear() { }
        public bool Contains(T item) => false;
        public void CopyTo(T[] array, int arrayIndex) { }
        public IEnumerator<T> GetEnumerator() => null;
        public int IndexOf(T item) => 0;
        public void Insert(int index, T item) { }
        public bool Remove(T item) => false;
        public void RemoveAt(int index) { }
        IEnumerator IEnumerable.GetEnumerator() => null;
    }
    public class Keyed<TKey, TValue> : IDictionary<TKey, TValue>
    {
        public TValue this[TKey key] { get => default; set { } }
        public ICollection<TKey> Keys => null;
        public ICollection<TValue> Values => null;
        public int Count => 0;
        public bool IsReadOnly => false;
        public void Add(TKey key, TValue value) { }
        void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) { }
        public void Clear() { }
        bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item) => false;
        public bool ContainsKey(TKey key) => false;
        void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) { }
        IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => null;
        public bool Remove(TKey key) => false;
        bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) => false;
        public bool TryGetValue(TKey key, out TValue value) { value = default; return false; }
        IEnumerator IEnumerable.GetEnumerator() => null;
    }
}

namespace S26_GenericOuter
{
    public interface IFoo<T> { T Get(); void Set(T value); }
    public class Outer<T>
    {
        public class Inner : IFoo<T> { T IFoo<T>.Get() => default; void IFoo<T>.Set(T value) { } }
        public class Implicit : IFoo<T[]> { public T[] Get() => null; public void Set(T[] value) { } }
        public class Nested<U> : IFoo<KeyValuePair<T, U>> { KeyValuePair<T, U> IFoo<KeyValuePair<T, U>>.Get() => default; void IFoo<KeyValuePair<T, U>>.Set(KeyValuePair<T, U> value) { } }
    }
}

namespace S27_OverloadsWithExplicit
{
    public interface IDo { void Do(int x); void Do(string s); void Do(int x, int y); }
    public class Mixed : IDo { void IDo.Do(int x) { } public void Do(string s) { } public void Do(int x, int y) { } public void Do(double d) { } }
    public class AllExplicit : IDo { void IDo.Do(int x) { } void IDo.Do(string s) { } void IDo.Do(int x, int y) { } public void Do(int x) { } }
}

namespace S28_Accessibility
{
    public interface IValue { int P { get; set; } }
    public class Wide : IValue { public int P { get; protected set; } int IValue.P { get => P; set { } } }
    public class Narrow2 { public virtual int P { get; protected set; } public virtual event EventHandler E { add { } remove { } } }
    public class Over : Narrow2 { public override int P { get; protected set; } public override event EventHandler E { add { } remove { } } }
}

namespace S29_SignatureShapes
{
    public struct Big { public long A, B, C, D; }
    public interface IShapes
    {
        void Refs(ref int a, out string b, in Big c);
        ref readonly Big Ref();
        T[][] Jagged<T>();
        List<int>[,] Rect();
        unsafe void Pointers(int* p, delegate*<int, void> f);
        void Optional(int a = 1, [CallerMemberName] string name = null);
        void Params(params int[] values);
    }
    public unsafe class Shapes : IShapes
    {
        Big big;
        void IShapes.Refs(ref int a, out string b, in Big c) { b = null; }
        ref readonly Big IShapes.Ref() => ref big;
        T[][] IShapes.Jagged<T>() => null;
        List<int>[,] IShapes.Rect() => null;
        void IShapes.Pointers(int* p, delegate*<int, void> f) { }
        void IShapes.Optional(int a, string name) { }
        void IShapes.Params(params int[] values) { }
    }
    public unsafe class ImplicitShapes : IShapes
    {
        Big big;
        public void Refs(ref int a, out string b, in Big c) { b = null; }
        public ref readonly Big Ref() => ref big;
        public T[][] Jagged<T>() => null;
        public List<int>[,] Rect() => null;
        public void Pointers(int* p, delegate*<int, void> f) { }
        public void Optional(int a = 1, [CallerMemberName] string name = null) { }
        public void Params(params int[] values) { }
    }
}

namespace S30_TwoInstantiations
{
    public interface IFoo<T> { void Do(T value); T Make(); }
    public class Explicit : IFoo<int>, IFoo<string> { void IFoo<int>.Do(int v) { } int IFoo<int>.Make() => 0; void IFoo<string>.Do(string v) { } string IFoo<string>.Make() => ""; }
    public class Implicit : IFoo<int>, IFoo<string> { public void Do(int v) { } public void Do(string v) { } public int Make() => 0; string IFoo<string>.Make() => ""; }
}

namespace S31_Diamond
{
    public interface IRoot { void M(); }
    public interface ILeft : IRoot { void L(); }
    public interface IRight : IRoot { void R(); }
    public class Both : ILeft, IRight { void IRoot.M() { } public void L() { } void IRight.R() { } }
    public class Plain : ILeft, IRight { public void M() { } public void L() { } public void R() { } }
}

namespace S32_NewSlotAndCollisions
{
    public class A { public virtual void M() { } public virtual void N(int x) { } }
    public class B : A { public new virtual void M() { } public override void N(int x) { } }
    public class C : B { public override void M() { } }
    public class Generic<T> { public virtual void Do(T x) { } public virtual void Do(int x) { } }
    public class Mixed : Generic<string> { public override void Do(string x) { } public override void Do(int x) { } }
}

namespace S33_StructsExplicit
{
    public interface IBox { int Value { get; } void Bump(); }
    public struct Counter : IBox { int v; int IBox.Value => v; void IBox.Bump() { v++; } public int Raw => v; }
    public struct Implicit : IBox { public int Value => 0; public void Bump() { } }
    public interface IConstrained { void Run<T>() where T : struct, IBox; }
    public class Runner : IConstrained { void IConstrained.Run<T>() { } }
}

namespace S34_PublicSurfaceOfInternalTypes
{
    internal interface IHidden { void A(); }
    public interface IShown : IHidden2 { }
    public interface IHidden2 { void B(); }
    internal class Impl : IHidden, IShown { void IHidden.A() { } void IHidden2.B() { } }
    public class Holder { internal IShown Make() => new Impl(); public IHidden2 Make2() => new Impl(); }
    public abstract class Abstract : IHidden2 { public abstract void B(); }
    internal sealed class Concrete : Abstract { public override void B() { } }
    public static class Creator { public static Abstract Create() => new Concrete(); }
}

namespace S35_Events
{
    public interface INotify { event EventHandler<EventArgs> Changed; event Action<int> Counted; }
    public class Explicit : INotify { event EventHandler<EventArgs> INotify.Changed { add { } remove { } } event Action<int> INotify.Counted { add { } remove { } } }
    public class Implicit : INotify { public event EventHandler<EventArgs> Changed; public event Action<int> Counted; protected virtual void OnChanged() => Changed?.Invoke(this, null); }
    public class FieldLike { public event EventHandler Raised; public static event Action Static; protected internal event EventHandler Guarded; }
}

namespace S36_ConstantsAndEnums
{
    [Flags] public enum Mode { None = 0, Read = 1, Write = 2 }
    public enum Small : byte { A, B }
    public static class Constants { public const int One = 1; public const string Name = "n"; public static readonly Mode Default = Mode.Read; public static int Mutable; }
    public class Holder { public Mode Mode; public Small Size { get; set; } public static Mode Parse(string s) => (Mode)Enum.Parse(typeof(Mode), s); }
}

namespace S37_DeepHierarchy
{
    public interface IA { void M(); }
    public abstract class L1 : IA { public abstract void M(); }
    public abstract class L2 : L1 { }
    public abstract class L3 : L2 { public override void M() { } protected virtual void Extra() { } }
    public class L4 : L3 { protected override void Extra() { } }
    public class L5 : L4, IA { void IA.M() { } }
}

namespace S38_DelegatesAndGenerics
{
    public delegate T Factory<out T>(string name);
    public delegate void Handler<in T>(T value);
    public class Registry<T> { public event Handler<T> Added; public Factory<T> Create; public void Register<U>(U item) where U : T { } }
    public class Specific : Registry<string> { }
}

namespace S39_PartlyPublicGroup
{
    // The interface is public but its method is internal: it is not API, yet the implementations are public.
    public interface IMutableEffect { internal object ToImmutable(); }
    public class BlurEffect : IMutableEffect { public object ToImmutable() => null; }
    public sealed class DropShadowEffect : IMutableEffect { public object ToImmutable() => null; }
    internal sealed class DirectionEffect : IMutableEffect { object IMutableEffect.ToImmutable() => null; }
}
