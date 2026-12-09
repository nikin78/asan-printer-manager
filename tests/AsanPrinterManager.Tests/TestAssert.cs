using System;

namespace AsanPrinterManager.Tests
{
    public sealed class TestAssertionException : Exception
    {
        public TestAssertionException(string message)
            : base(message)
        {
        }
    }

    public static class TestAssert
    {
        public static void IsTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new TestAssertionException("Assert.IsTrue failed: " + (message ?? string.Empty));
            }
        }

        public static void IsFalse(bool condition, string message)
        {
            if (condition)
            {
                throw new TestAssertionException("Assert.IsFalse failed: " + (message ?? string.Empty));
            }
        }

        public static void AreEqual<T>(T expected, T actual, string message)
        {
            bool eq = object.Equals(expected, actual);
            if (!eq)
            {
                throw new TestAssertionException(string.Format(
                    "Assert.AreEqual failed ({0}): expected=[{1}], actual=[{2}]",
                    message ?? string.Empty,
                    expected,
                    actual));
            }
        }

        public static void NotNull(object value, string message)
        {
            if (value == null)
            {
                throw new TestAssertionException("Assert.NotNull failed: " + (message ?? string.Empty));
            }
        }

        public static void Contains(string haystack, string needle, string message)
        {
            if (haystack == null || haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0)
            {
                throw new TestAssertionException(string.Format(
                    "Assert.Contains failed ({0}): '{1}' not found in '{2}'",
                    message ?? string.Empty,
                    needle,
                    haystack ?? "<null>"));
            }
        }

        public static void DoesNotContain(string haystack, string forbiddenNeedle, string message)
        {
            if (haystack != null && haystack.IndexOf(forbiddenNeedle, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                throw new TestAssertionException(string.Format(
                    "Assert.DoesNotContain failed ({0}): forbidden '{1}' was found!",
                    message ?? string.Empty,
                    forbiddenNeedle));
            }
        }
    }
}
