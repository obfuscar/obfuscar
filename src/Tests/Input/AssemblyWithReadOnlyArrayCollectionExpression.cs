using System.Collections.Generic;

namespace TestClasses
{
    public enum MyEnum
    {
        OptionA,
        OptionB
    }

    public class ReadOnlyArrayCollectionExpressionUser
    {
        private int _count;

        private void Set(IEnumerable<MyEnum> options)
        {
            foreach (var _ in options) _count++;
        }

        public static string Test()
        {
            var obj = new ReadOnlyArrayCollectionExpressionUser();
            obj.Set([MyEnum.OptionA, MyEnum.OptionB]);
            return obj._count == 2 ? "ok" : "fail";
        }
    }
}
