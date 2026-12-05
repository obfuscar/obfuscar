namespace TestClasses
{
    public class Greeter
    {
        private string _prefix = "pre-";

        public string Greet(string name)
        {
            string message = "Hello, " + name;
            if (name.Length > 3)
            {
                message += "!";
            }

            return _prefix + message;
        }

        public int Sum(int[] values)
        {
            int total = 0;
            foreach (var value in values)
            {
                total += value;
            }

            return total;
        }
    }
}
