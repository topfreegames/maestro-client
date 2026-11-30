using System;

internal static class MaestroDotnetLog
{
    internal static void Log(string message)
    {
        Console.WriteLine(message);
    }

    internal static void LogError(string message)
    {
        Console.Error.WriteLine(message);
    }
}
