namespace YARG.Core.Logging
{
    internal static class YargLogger
    {
        internal static void LogFormatWarning<T1, T2>(string message, T1 first, T2 second) =>
            System.Console.Error.WriteLine(message, first, second);
    }
}
