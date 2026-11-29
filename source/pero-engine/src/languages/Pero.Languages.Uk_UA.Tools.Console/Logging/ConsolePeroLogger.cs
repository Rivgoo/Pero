using Pero.Core.Observability;

namespace Pero.Languages.Uk_UA.Tools.Console.Logging;

public sealed class ConsolePeroLogger : IPeroLogger
{
    private readonly PeroLogLevel _minLevel;
    private readonly Lock _syncRoot = new();

    public ConsolePeroLogger(PeroLogLevel minLevel = PeroLogLevel.Warning) =>
        _minLevel = minLevel;

    public bool IsEnabled(PeroLogLevel level) => level >= _minLevel;

    public void Log(
        PeroLogLevel level,
        string category,
        string eventCode,
        string message,
        Exception? exception = null)
    {
        if (!IsEnabled(level))
            return;

        lock (_syncRoot)
        {
            ConsoleColor previousColor = System.Console.ForegroundColor;
            System.Console.ForegroundColor = level switch
            {
                PeroLogLevel.Error => ConsoleColor.Red,
                PeroLogLevel.Warning => ConsoleColor.Yellow,
                _ => ConsoleColor.DarkGray
            };

            System.Console.WriteLine($"\n[{level}] [{category}] [{eventCode}] {message}");
            if (exception is not null)
                System.Console.WriteLine(exception);

            System.Console.ForegroundColor = previousColor;
        }
    }
}
