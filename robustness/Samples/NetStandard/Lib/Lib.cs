ref struct Inner { public int X; }
ref struct Outer { public Inner Value; }

class Disposable : System.IDisposable { public void Dispose() { } }

public class Entry
{
    public static string Forwarded()
    {
        ((System.IDisposable)new Disposable()).Dispose();
        return "ok";
    }

    public static string RefStruct()
    {
        var o = new Outer();
        o.Value.X = 1;
        return "ok";
    }
}
