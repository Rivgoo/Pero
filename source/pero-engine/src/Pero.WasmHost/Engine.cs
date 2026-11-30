using System.Runtime.InteropServices.JavaScript;
using Pero.Host.Json;

namespace Pero.WasmHost;

/// <summary>
/// WebAssembly JSExport shim forwarding browser worker calls directly into <see cref="JsonEngineHost"/>.
/// Preserves exact JSInterop exports expected by <c>WasmLoader.ts</c>.
/// </summary>
public static partial class Engine
{
    private static readonly JsonEngineHost _host = new();

    [JSExport]
    public static Task<string> InitializeAsync(string? optionsJson = null) =>
        _host.InitializeAsync(optionsJson);

    [JSExport]
    public static void SetDebugLogging(bool enabled) =>
        _host.SetDebugLogging(enabled);

    [JSExport]
    public static string Analyze(string requestJson) =>
        _host.Analyze(requestJson);

    [JSExport]
    public static string AnalyzeIncremental(string requestJson) =>
        _host.AnalyzeIncremental(requestJson);

    [JSExport]
    public static string Inspect(string requestJson) =>
        _host.Inspect(requestJson);

    [JSExport]
    public static string LookupWord(string requestJson) =>
        _host.LookupWord(requestJson);

    [JSExport]
    public static string GetCatalog() =>
        _host.GetCatalog();

    [JSExport]
    public static string UpdateUserLexicon(string requestJson) =>
        _host.UpdateUserLexicon(requestJson);
}
