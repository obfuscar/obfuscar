using System.Threading;

namespace TestClasses
{
    public class NullDefaultParameterUser
    {
        public NullDefaultParameterUser(object mapper = null, CancellationToken cancel = default, int number = 5)
        {
        }
    }
}
