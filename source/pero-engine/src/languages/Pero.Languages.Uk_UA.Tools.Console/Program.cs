using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Pero.Languages.Uk_UA.Tools.Console;
using Pero.Languages.Uk_UA.Tools.Console.Commands;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
    ? Encoding.Unicode
    : Encoding.UTF8;

AppDomain.CurrentDomain.UnhandledException += static (_, args) =>
{
    if (args.ExceptionObject is Exception ex)
        PrintFatalError(ex.ToString());
};

try
{
    if (args.Length >= 3 && string.Equals(args[0], "build-anagram", StringComparison.OrdinalIgnoreCase))
    {
        int maxEntries = args.Length >= 4 &&
                         int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedMax) &&
                         parsedMax > 0
            ? parsedMax
            : 180_000;

        Environment.ExitCode = BuildAnagramIndexCommand.ExecuteBatch(args[1], args[2], maxEntries);
        return;
    }

    if (args.Length >= 4 && string.Equals(args[0], "generate-benchmarks", StringComparison.OrdinalIgnoreCase))
    {
        int quota = args.Length >= 5 &&
                    int.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedQuota) &&
                    parsedQuota > 0
            ? parsedQuota
            : 40;

        int seed = args.Length >= 6 &&
                   int.TryParse(args[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSeed) &&
                   parsedSeed > 0
            ? parsedSeed
            : 2026;

        Environment.ExitCode = GenerateTestsCommand.ExecuteBatchBenchmarks(args[1], args[2], args[3], quota, seed);
        return;
    }

    var app = new Application();
    app.Run();
}
catch (IOException ex)
{
    PrintFatalError(ex.ToString());
    Environment.ExitCode = 1;
}
catch (UnauthorizedAccessException ex)
{
    PrintFatalError(ex.ToString());
    Environment.ExitCode = 1;
}
catch (InvalidDataException ex)
{
    PrintFatalError(ex.ToString());
    Environment.ExitCode = 1;
}
catch (JsonException ex)
{
    PrintFatalError(ex.ToString());
    Environment.ExitCode = 1;
}
catch (InvalidOperationException ex)
{
    PrintFatalError(ex.ToString());
    Environment.ExitCode = 1;
}

static void PrintFatalError(string detail)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("\n[CRITICAL ERROR] The application terminated unexpectedly:");
    Console.WriteLine(detail);
    Console.ResetColor();
    if (!Console.IsInputRedirected)
    {
        Console.WriteLine("\nPress any key to exit...");
        Console.ReadKey(intercept: true);
    }
}
