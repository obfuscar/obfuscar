namespace TestClasses
{
    public class FieldAccessLevels
    {
        private int _private;
        internal int _internal;
        protected int _protected;
        protected internal int _protectedInternal;
        private protected int _privateProtected;
        public int _public;

        public int Sum()
        {
            return _private + _internal + _protected + _protectedInternal + _privateProtected + _public;
        }
    }
}
