namespace Pero.Core.Observability;

public sealed class NullPeroLogger : IPeroLogger
{
    private NullPeroLogger()
    {
    }

    public static NullPeroLogger Instance { get; } = new();

    public bool IsEnabled(PeroLogLevel level) => false;

    public void Log(
        PeroLogLevel level,
        string category,
        string eventCode,
        string message,
        Exception? exception = null)
    {
    }
}
