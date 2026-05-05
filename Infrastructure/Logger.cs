using System.Collections.Concurrent;

namespace Lab13.Infrastructure;

public enum LogLevel
{
    Info,
    Warning,
    Error
}

public static class Logger
{
    private static readonly object LockObject = new();

    public static void Info(string component, string message)
    {
        Log(LogLevel.Info, component, message);
    }

    public static void Warning(string component, string message)
    {
        Log(LogLevel.Warning, component, message);
    }

    public static void Error(string component, string message)
    {
        Log(LogLevel.Error, component, message);
    }

    public static void Error(string component, string message, Exception exception)
    {
        Log(LogLevel.Error, component, $"{message} — {exception.Message}");
    }

    private static void Log(LogLevel level, string component, string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        var levelStr = level switch
        {
            LogLevel.Info => "INFO",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERROR",
            _ => "INFO"
        };

        var logLine = $"[{timestamp}] [{levelStr}] [{component}] {message}";

        lock (LockObject)
        {
            var originalColor = Console.ForegroundColor;
            Console.ForegroundColor = level switch
            {
                LogLevel.Warning => ConsoleColor.Yellow,
                LogLevel.Error => ConsoleColor.Red,
                _ => originalColor
            };
            Console.WriteLine(logLine);
            Console.ForegroundColor = originalColor;
        }
    }
}
