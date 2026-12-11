// Each check is a minimal reproduction of one obfuscation defect. Keep the types of different checks
// separate, so one broken type does not hide the result of another check.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

class Program
{
    static int failures, total;

    static void Main()
    {
        Check("nested-base-type", () => Nested.Run());
        Check("typeof-constructed-generic", () => TypeOf(nameof(TypeOfCases.Generic)));
        Check("typeof-generic-argument", () => TypeOf(nameof(TypeOfCases.Argument)));
        Check("typeof-in-generic-outer", () => TypeOf(nameof(TypeOfCases.InGeneric)));
        Check("typeof-plain", () => TypeOf(nameof(TypeOfCases.Plain)));
        Check("typeof-name-with-comma", () => StateMachine());
        Check("generic-overload-matching", () => Overloads());
        Check("generic-and-non-generic-interface-methods", () =>
        {
            ICustomAttributeProvider a = new Provider();
            a.GetCustomAttributes(true);
            IGenericProvider g = new Provider();
            g.GetCustomAttributes<int>(true);
            return true;
        });
        Check("explicit-implementation-and-virtual", () =>
        {
            IMatch m = new Typed<int>();
            return m.Matches(1) && new Typed<int>().Matches(1);
        });
        Check("external-interface-implementation", () =>
        {
            ((IDisposable)new Resource()).Dispose();
            return true;
        });
        Check("same-full-name-as-external-base", () =>
        {
            new Local().Use();
            return new Leaf().Send() == "leaf";
        });
        Check("module-initializer", () => Startup.Ran);
        Check("ref-readonly-override-in-generic-base", () => new IntLookup<string>().Find(1) == null);
        Check("override-with-the-signature-of-a-final-method", () => RunClock());
        Check("function-pointer-parameter", () => Pointers.Run());
        Check("unsafe-accessor", () => UnsafeAccessors.Run());
        Check("generic-base-with-instantiated-signature", () => { new MenuHandler().Run(); return true; });
        Console.WriteLine($"SUMMARY {total - failures}/{total}");
    }

    static void Check(string name, Func<bool> check)
    {
        total++;
        try
        {
            if (check())
                return;
            Console.WriteLine($"FAIL {name}: wrong result");
        }
        catch (Exception e)
        {
            var inner = e.InnerException ?? e;
            Console.WriteLine($"FAIL {name}: {inner.GetType().Name}: {inner.Message.Split('\n')[0]}");
        }

        failures++;
    }

    // A separate method, so a type which fails to load does not stop the other checks.
    static bool RunClock()
    {
        new HistoricalClock().Run();
        return true;
    }

    static bool TypeOf(string method)
    {
        var info = typeof(TypeOfCases).GetMethod(Names.Of(method));
        return info.GetCustomAttribute<TagAttribute>().Type == (Type)info.Invoke(null, null);
    }

    static bool StateMachine()
    {
        foreach (var method in typeof(Server).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            var attribute = method.GetCustomAttribute<AsyncStateMachineAttribute>();
            if (attribute != null)
                return attribute.StateMachineType != null;
        }

        return false;
    }

    static bool Overloads()
    {
        var stack = new Stack<string>();
        var result = Extensions.AddTo("x", new List<int>());
        Extensions.AddTo(stack, "y");
        return result == "x" && stack.Count == 1;
    }
}

// Maps the source name of a TypeOfCases method to its name after obfuscation.
static class Names
{
    public static string Of(string source)
    {
        foreach (var method in typeof(TypeOfCases).GetMethods())
        {
            var label = method.GetCustomAttribute<LabelAttribute>();
            if (label != null && label.Value == source)
                return method.Name;
        }

        return source;
    }
}

class TagAttribute : Attribute
{
    public Type Type;
    public TagAttribute(Type type) => Type = type;
}

class LabelAttribute : Attribute
{
    public string Value;
    public LabelAttribute(string value) => Value = value;
}

class Top { }
class Gen<T> { public class In { } }

static class TypeOfCases
{
    [Label("Generic"), Tag(typeof(Gen<int>))] public static Type Generic() => typeof(Gen<int>);
    [Label("Argument"), Tag(typeof(List<Top>))] public static Type Argument() => typeof(List<Top>);
    [Label("InGeneric"), Tag(typeof(Gen<int>.In))] public static Type InGeneric() => typeof(Gen<int>.In);
    [Label("Plain"), Tag(typeof(Top))] public static Type Plain() => typeof(Top);
}

// Issue #626.
static class Nested
{
    abstract class Base { public abstract bool Reserve(long bytes); }
    sealed class Derived : Base { public override bool Reserve(long bytes) => bytes > 0; }
    public static bool Run() => new Derived().Reserve(1);
}

class Request { }
class Response { }
interface IHandler<TIn, TOut> { Task<TOut> Handle(TIn input); }

class Server : IHandler<Request, Response>
{
    async Task<Response> IHandler<Request, Response>.Handle(Request input)
    {
        await Task.Yield();
        return null;
    }
}

static class Extensions
{
    // Other takes the first new name, which forces different new names for the two AddTo overloads.
    public static void Other<T>(Stack<T> s, T t) { }

    public static T AddTo<T>(T t, List<int> l)
    {
        l.Add(1);
        return t;
    }

    public static void AddTo<T>(Stack<T> s, T t) => s.Push(t);
}

interface IGenericProvider { T[] GetCustomAttributes<T>(bool inherit); }

class Provider : IGenericProvider, ICustomAttributeProvider
{
    public T[] GetCustomAttributes<T>(bool inherit) => null;
    public object[] GetCustomAttributes(bool inherit) => null;
    public object[] GetCustomAttributes(Type type, bool inherit) => null;
    public bool IsDefined(Type type, bool inherit) => false;
}

interface IMatch { bool Matches(object o); }

abstract class Match : IMatch
{
    internal virtual bool Matches(object o) => true;
    bool IMatch.Matches(object o) => Matches(o);
}

class Typed<T> : Match
{
    internal override bool Matches(object o) => o is T;
}

class Resource : IDisposable
{
    public void Dispose() { }
}

class Leaf : Dep.Transport
{
    protected override string OnSend(int x) => "leaf";
}

namespace Dep
{
    abstract class Channel
    {
        protected internal abstract void OnSend(int x);
        public void Use() { }
    }
}

class Local : Dep.Channel
{
    protected internal override void OnSend(int x) { }
}

static class Startup
{
    public static bool Ran;

    [ModuleInitializer]
    internal static void Register() => Ran = true;
}

abstract class Lookup<TKey, TValue>
{
    private protected TValue empty;

    internal abstract ref readonly TValue Find(TKey key);
}

class IntLookup<T> : Lookup<int, T>
{
    internal override ref readonly T Find(int key) => ref empty;
}

interface IClock { void Schedule(long due); }

// In HistoricalClock, TTime is long and ScheduleAbsolute has the signature of the final method Schedule.
abstract class ClockBase<TTime> : IClock
{
    public abstract void ScheduleAbsolute(TTime due);
    // Declared last: the runtime looks for the method to override from the end of the base type.
    public void Schedule(long due) { }
}

class HistoricalClock : ClockBase<long>
{
    public override void ScheduleAbsolute(long due) { }

    public void Run()
    {
        ((IClock)this).Schedule(1);
        ScheduleAbsolute(1);
    }
}

static unsafe class Pointers
{
    public static bool Run() => Holder<string>.Apply(1, &Twice) == 2;

    static int Twice(int x) => x * 2;

    static class Holder<T>
    {
        public static int Apply<TValue>(TValue value, delegate*<TValue, TValue> f) => (int)(object)f(value);
    }
}

class Secret
{
    private int value = 41;
    private int Next() => value + 1;
    private static string Name => "secret";
}

static class UnsafeAccessors
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "value")]
    static extern ref int Value(Secret secret);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Next")]
    static extern int Next(Secret secret);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "get_Name")]
    static extern string Name(Secret secret);

    public static bool Run() => Value(new Secret()) == 41 && Next(new Secret()) == 42 && Name(null) == "secret";
}

// In MenuHandler, TPlatform is object, so Connect has the signature of OnDisconnect.
abstract class Handler<TVirtual, TPlatform>
{
    protected virtual void Connect(TPlatform view) { }
    private protected virtual void OnDisconnect(object view) { }
    public void Run() { OnDisconnect(null); }
}

class MenuHandler : Handler<int, object>
{
    private protected override void OnDisconnect(object view) { }
}
