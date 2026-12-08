namespace Dep
{
    // Not obfuscated. The app declares its own internal Dep.Channel with the same full name.
    public abstract class Channel
    {
        protected abstract string OnSend(int x);
        public string Send() => OnSend(1);
    }

    public abstract class Transport : Channel { }
}
