using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Pero.Languages.Uk_UA.Tools.Console;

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
    Console.WriteLine("\nPress any key to exit...");
    Console.ReadKey(intercept: true);
}
