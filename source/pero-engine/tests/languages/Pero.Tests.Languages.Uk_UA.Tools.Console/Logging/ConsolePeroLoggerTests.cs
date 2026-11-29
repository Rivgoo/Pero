using Pero.Core.Observability;
using Pero.Languages.Uk_UA.Tools.Console.Logging;
using Pero.Tests.Languages.Uk_UA.Tools.Console.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Logging;

[Collection(SequentialConsoleCollection.Name)]
public sealed class ConsolePeroLoggerTests
{
    [Fact]
    public void IsEnabled_RespectsConfiguredMinimumLogLevel()
    {
        var warningLogger = new ConsolePeroLogger(PeroLogLevel.Warning);

        warningLogger.IsEnabled(PeroLogLevel.Trace).Should().BeFalse();
        warningLogger.IsEnabled(PeroLogLevel.Debug).Should().BeFalse();
        warningLogger.IsEnabled(PeroLogLevel.Information).Should().BeFalse();
        warningLogger.IsEnabled(PeroLogLevel.Warning).Should().BeTrue();
        warningLogger.IsEnabled(PeroLogLevel.Error).Should().BeTrue();

        var traceLogger = new ConsolePeroLogger(PeroLogLevel.Trace);
        foreach (PeroLogLevel level in Enum.GetValues<PeroLogLevel>())
            traceLogger.IsEnabled(level).Should().BeTrue();
    }

    [Fact]
    public void Log_FiltersBelowMinLevel_AndFormatsWithAndWithoutExceptions()
    {
        TextWriter originalOut = System.Console.Out;
        TextWriter originalError = System.Console.Error;
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();

        try
        {
            System.Console.SetOut(outWriter);
            System.Console.SetError(errWriter);

            var logger = new ConsolePeroLogger(PeroLogLevel.Information);
            logger.Log(PeroLogLevel.Debug, "Ngram", "Skip", "Should not appear");
            logger.Log(PeroLogLevel.Information, "Ngram", "Ngram.Spill", "Spilled chunk #1");
            logger.Log(PeroLogLevel.Warning, "Pack", "UK_NGRAM_MISSING", "Fallback active");
            logger.Log(
                PeroLogLevel.Error,
                "Compiler",
                "Compile.Io",
                "Disk failure",
                new InvalidOperationException("Corrupt state"));

            string output = outWriter.ToString();
            output.Should().NotContain("Should not appear");
            output.Should().Contain("[Information] [Ngram] [Ngram.Spill] Spilled chunk #1");
            output.Should().Contain("[Warning] [Pack] [UK_NGRAM_MISSING] Fallback active");
            output.Should().Contain("[Error] [Compiler] [Compile.Io] Disk failure");
            output.Should().Contain("InvalidOperationException: Corrupt state");
            errWriter.ToString().Should().BeEmpty();
        }
        finally
        {
            System.Console.SetOut(originalOut);
            System.Console.SetError(originalError);
        }
    }
}
