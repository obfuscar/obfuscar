using System;
using System.Linq;

int failures = 0;
void Check(string name, Func<bool> check)
{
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

var library = typeof(Entry).Assembly;
Check("type-forwarded-interface", () => Entry.Forwarded() == "ok");
// The two structs in the library are ref structs. The runtime recognizes them by the name of the
// IsByRefLikeAttribute which the compiler embeds into a netstandard2.0 assembly.
Check("embedded-compiler-attributes", () => library.GetTypes().Count(t => t.IsValueType && t.IsByRefLike) == 2);
Console.WriteLine($"SUMMARY {2 - failures}/2");
