using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace ObfuscarTests
{
    // Obfuscated generic code must still run: every kind of token operand in a generic body is written back
    // to the same member (issue #629 was a nil token for ldtoken of a field of a generic instance).
    public class GenericIlOperandTests
    {
        private const string Source = @"
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

public class Box<T>
{
    public T Value;
    public static int Count;
    public Box() { Count++; }
    public Box(T value) : this() { Value = value; }
    public virtual T Get() => Value;
    public TOut Map<TOut>(Func<T, TOut> map) => map(Value);
    public class Inner<U> { public T Outer; public U Own; public Inner(T t, U u) { Outer = t; Own = u; } }
}

public class IntBox : Box<int>
{
    public override int Get() => Value + 1;
}

public struct Pair<A, B> { public A First; public B Second; }

public class Shapes
{
    // ldfld, stfld, ldflda, ldsfld, stsfld on an open and on a closed generic instance
    public static int Fields<T>(T value)
    {
        var box = new Box<T>(value);
        box.Value = value;
        ref T slot = ref box.Value;
        slot = value;
        Box<int>.Count += 0;
        return Box<T>.Count + Box<int>.Count * 0;
    }

    // ldtoken field / method / constructor / type, reached through expression trees
    public static int Trees<T>(T captured, IEnumerable<T> values)
    {
        Expression<Func<Box<T>, T>> field = b => b.Value;
        Expression<Func<Box<T>, T>> call = b => b.Get();
        Expression<Func<Box<int>>> make = () => new Box<int>(3);
        Expression<Func<Box<T>, bool>> contains = b => values.Contains(b.Value);
        Expression<Func<Box<T>, bool>> equal = b => EqualityComparer<T>.Default.Equals(b.Value, captured);
        var item = new Box<T>(captured);
        int sum = 0;
        if (field.Compile()(item).Equals(captured)) sum++;
        if (call.Compile()(item).Equals(captured)) sum++;
        if (make.Compile()().Value == 3) sum++;
        if (contains.Compile()(item) == values.Contains(captured)) sum++;
        if (equal.Compile()(item)) sum++;
        return sum;
    }

    // ldftn and ldvirtftn of members of a generic instance, delegates over open generic methods
    public static int Delegates<T>(T value)
    {
        var box = new Box<T>(value);
        Func<T> get = box.Get;
        Func<Func<T, int>, int> map = box.Map<int>;
        Func<T, int> hash = v => v.GetHashCode();
        Box<int> virtualBox = new IntBox { Value = 4 };
        Func<int> virtualGet = virtualBox.Get;
        return (get().Equals(value) ? 1 : 0) + (map(hash) == hash(value) ? 1 : 0) + virtualGet();
    }

    // newobj, initobj, sizeof, box, unbox.any, isinst, castclass, ldelema, constrained. call, ldtoken of type
    public static int Operators<T>(T value) where T : IComparable<T>
    {
        var pair = new Pair<T, T[]> { First = value, Second = new[] { value, default(T) } };
        object boxed = pair;
        var back = (Pair<T, T[]>)boxed;
        int sum = back.Second.Length;
        sum += value.CompareTo(back.First) == 0 ? 1 : 0;
        ref T element = ref back.Second[0];
        sum += element.Equals(value) ? 1 : 0;
        sum += (boxed is Pair<T, T[]>) ? 1 : 0;
        sum += typeof(Box<>).GetGenericArguments().Length + typeof(T[]).GetArrayRank();
        sum += System.Runtime.CompilerServices.Unsafe.SizeOf<T>() > 0 ? 1 : 0;
        return sum;
    }

    // nested generic types
    public static int Nested<T, U>(T outer, U own)
    {
        var inner = new Box<T>.Inner<U>(outer, own);
        return inner.Outer.Equals(outer) && inner.Own.Equals(own) ? 1 : 0;
    }

    // iterator and async state machines hold fields of generic instances
    public static IEnumerable<T> Iterate<T>(IEnumerable<T> source)
    {
        foreach (var item in source) yield return item;
    }

    public static async Task<T> Wait<T>(T value)
    {
        await Task.Yield();
        return value;
    }

    public static int Machines<T>(T value)
    {
        int sum = Iterate(new[] { value, value }).Count();
        sum += Wait(value).GetAwaiter().GetResult().Equals(value) ? 1 : 0;
        return sum;
    }
}

public class Entry
{
    public static int Run()
    {
        int result = Shapes.Fields(5) + Shapes.Fields(""s"");
        result += Shapes.Trees(7, new[] { 1, 7 }) * 10;
        result += Shapes.Delegates(""x"") * 100;
        result += Shapes.Operators(9) * 1000;
        result += Shapes.Nested(1, ""u"") * 10000;
        result += Shapes.Machines(2.5) * 100000;
        return result;
    }
}";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GenericBodiesStillRun(bool keepPublicApi)
        {
            string input = ReferenceGraphTests.NewDirectory();
            ReferenceGraphTests.Compile(input, "GenericIl", Source,
                typeof(System.Linq.Queryable).Assembly.Location, typeof(System.Linq.Enumerable).Assembly.Location,
                typeof(System.Linq.Expressions.Expression).Assembly.Location,
                typeof(System.Collections.Generic.List<>).Assembly.Location,
                typeof(System.Threading.Tasks.Task).Assembly.Location,
                typeof(System.Runtime.CompilerServices.Unsafe).Assembly.Location,
                Assembly.Load("System.Runtime").Location);

            int expected = Run(Path.Combine(input, "GenericIl.dll"));
            string output = ReferenceGraphTests.Obfuscate(input, keepPublicApi, "GenericIl");

            Assert.Equal(expected, Run(Path.Combine(output, "GenericIl.dll")));
        }

        private static int Run(string path)
        {
            var assembly = Assembly.Load(File.ReadAllBytes(path));
            var entry = assembly.GetTypes().Single(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Any(m => m.ReturnType == typeof(int) && m.GetParameters().Length == 0 && m.DeclaringType == t && t.GetMethods(BindingFlags.Public | BindingFlags.Static).Length == 1));
            return (int)entry.GetMethods(BindingFlags.Public | BindingFlags.Static).Single().Invoke(null, null);
        }
    }
}
