#nullable enable
using System;

namespace TestClasses
{
    internal enum Mode : byte
    {
        Off,
        On
    }

    internal class MarkerAttribute : Attribute
    {
        public MarkerAttribute(Type type)
        {
        }

        public Mode Mode;

        public object? Value { get; set; }
    }

    public class Target
    {
    }

    public interface IHolder<T>
    {
    }

    public class Subject : IHolder<string?>
    {
        [return: Marker(typeof(Target), Mode = Mode.On, Value = Mode.On)]
        public string? Returns() => null;

        public void Constrained<[Marker(typeof(Target))] T>() where T : class?, IHolder<string?>
        {
        }
    }
}
