namespace TestClasses
{
    public static class OuterWithDerived
    {
        internal abstract class NestedBase
        {
            public abstract bool Reserve(long bytes);
        }

        private sealed class NestedDerived : NestedBase
        {
            public override bool Reserve(long bytes) => bytes > 0;
        }

        internal abstract class GenericBase<T>
        {
            public abstract bool Accept(T value);
        }

        private sealed class GenericDerived : GenericBase<long>
        {
            public override bool Accept(long value) => value > 0;
        }

        public static bool Run(long bytes) =>
            new NestedDerived().Reserve(bytes) && new GenericDerived().Accept(bytes);
    }
}
