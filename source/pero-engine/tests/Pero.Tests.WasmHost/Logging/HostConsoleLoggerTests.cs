using Pero.Core.Observability;
using Pero.Host.Json.Logging;
using Pero.Tests.WasmHost.Fixtures;

namespace Pero.Tests.WasmHost.Logging;

[Collection(SequentialHostConsoleCollection.Name)]
public sealed class HostConsoleLoggerTests
{
    [Fact]
    public void IsEnabled_RespectsDebugToggleWhileAlwaysEnablingWarningsAndErrors()
    {
        var logger = new HostConsoleLogger();

        logger.IsEnabled(PeroLogLevel.Trace).Should().BeFalse();
        logger.IsEnabled(PeroLogLevel.Debug).Should().BeFalse();
        logger.IsEnabled(PeroLogLevel.Information).Should().BeFalse();
        logger.IsEnabled(PeroLogLevel.Warning).Should().BeTrue();
        logger.IsEnabled(PeroLogLevel.Error).Should().BeTrue();

        logger.SetDebugEnabled(true);
        logger.IsEnabled(PeroLogLevel.Trace).Should().BeFalse();
        logger.IsEnabled(PeroLogLevel.Debug).Should().BeTrue();
        logger.IsEnabled(PeroLogLevel.Information).Should().BeTrue();
        logger.IsEnabled(PeroLogLevel.Warning).Should().BeTrue();
        logger.IsEnabled(PeroLogLevel.Error).Should().BeTrue();

        logger.SetDebugEnabled(false);
        logger.IsEnabled(PeroLogLevel.Debug).Should().BeFalse();
    }

    [Fact]
    public void Log_RoutesErrorsToStandardError_AndWarningsDebugToStandardOutput()
    {
        TextWriter originalOut = Console.Out;
        TextWriter originalError = Console.Error;
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);
            Console.SetError(errWriter);

            var logger = new HostConsoleLogger();
            logger.Log(PeroLogLevel.Debug, "Host", "DebugSkipped", "Hidden when debug off");
            logger.Log(PeroLogLevel.Warning, "Pack", "UK_NGRAM_MISSING", "Fallback active");

            logger.SetDebugEnabled(true);
            logger.Log(PeroLogLevel.Debug, "Host", "DebugShown", "Visible when debug on");
            logger.Log(
                PeroLogLevel.Error,
                "Engine",
                "InitFailed",
                "Crash",
                new InvalidOperationException("Corrupt header"));

            string stdOut = outWriter.ToString();
            string stdErr = errWriter.ToString();

            stdOut.Should().NotContain("Hidden when debug off");
            stdOut.Should().Contain("[Pero:Warning] [Pack] [UK_NGRAM_MISSING] Fallback active");
            stdOut.Should().Contain("[Pero:Debug] [Host] [DebugShown] Visible when debug on");
            stdErr.Should().Contain("[Pero:Error] [Engine] [InitFailed] Crash | InvalidOperationException: Corrupt header");
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }
}
