using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Morphology;
using Pero.Core.Resources;
using Pero.Engine;
using Pero.Engine.Data.Lexicon;
using Pero.Host.Json.Contracts;
using Pero.Host.Json.Logging;
using Pero.Languages.Uk_UA;

namespace Pero.Host.Json;

/// <summary>
/// Platform-agnostic, AOT/trimming-safe JSON Anti-Corruption Layer orchestrating <see cref="IPeroEngine"/>.
/// Shared by <c>Pero.WasmHost</c> and directly testable in desktop xUnit suites without WASM RID coupling.
/// </summary>
public sealed class JsonEngineHost : IDisposable
{
    private const string FallbackEngineVersion = "2.0.0";

    private readonly HostConsoleLogger _logger = new();
    private readonly Lock _syncRoot = new();
    private readonly Dictionary<LanguageCode, InMemoryUserLexicon> _userLexicons = [];
    private readonly Func<ILanguagePack> _languagePackFactory;
    private readonly Func<IResourceProvider> _resourceProviderFactory;
    private readonly LanguageCode _defaultLanguage;

    private PeroEngine? _engine;
    private Task<string>? _initializationTask;
    private bool _disposed;

    public JsonEngineHost()
        : this(
            static () => new UkrainianLanguagePack(),
            UkrainianLanguagePack.CreateEmbeddedResourceProvider,
            LanguageCode.UkUa)
    {
    }

    internal JsonEngineHost(
        Func<ILanguagePack> languagePackFactory,
        Func<IResourceProvider> resourceProviderFactory,
        LanguageCode? defaultLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(languagePackFactory);
        ArgumentNullException.ThrowIfNull(resourceProviderFactory);

        _languagePackFactory = languagePackFactory;
        _resourceProviderFactory = resourceProviderFactory;
        _defaultLanguage = defaultLanguage ?? LanguageCode.UkUa;
    }

    public Task<string> InitializeAsync(string? optionsJson = null)
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return Task.FromResult(SerializeInitError(FallbackEngineVersion, EngineErrors.EngineDisposed()));

            if (_initializationTask is { IsCompleted: true } completedTask &&
                _engine is not null &&
                _engine.IsLanguageInitialized(_defaultLanguage))
            {
                if (!string.IsNullOrWhiteSpace(optionsJson))
                    ApplyInitializationOptions(optionsJson);

                return completedTask;
            }

            if (_initializationTask is { IsCompleted: false } inFlight)
                return inFlight;

            _initializationTask = ExecuteInitializeAsync(optionsJson);
            return _initializationTask;
        }
    }

    public void SetDebugLogging(bool enabled) =>
        _logger.SetDebugEnabled(enabled);

    public string Analyze(string requestJson)
    {
        var stopwatch = Stopwatch.StartNew();
        string requestId = TryExtractRequestId(requestJson);

        if (!TryDeserialize(requestJson, HostJsonContext.RelaxedContext.HostAnalyzeRequestDto, out HostAnalyzeRequestDto? request, out Error? parseError) ||
            request is null)
        {
            return SerializeAnalyzeError(requestId, parseError!);
        }

        requestId = ResolveRequestId(request.RequestId, requestId);

        if (!TryAcquireReadyEngine(request.LanguageCode, out PeroEngine? engine, out Error? stateError) || engine is null)
            return SerializeAnalyzeError(requestId, stateError!);

        Result<LanguageCode> langResult = LanguageCode.Parse(request.LanguageCode);
        if (langResult.IsFailure)
            return SerializeAnalyzeError(requestId, langResult.Error);

        Result<AnalysisProfile> profileResult = HostMapper.BuildAnalysisProfile(
            request.DisabledRules,
            request.DisabledCategories,
            request.SeverityOverrides,
            request.SessionIgnoredWords,
            request.LanguageOptions,
            request.MaxSuggestionsPerDiagnostic);

        if (profileResult.IsFailure)
            return SerializeAnalyzeError(requestId, profileResult.Error);

        var command = new AnalysisCommand(
            request.Text ?? string.Empty,
            langResult.Value,
            profileResult.Value,
            request.IncludeTelemetry);

        Result<AnalysisReport> reportResult = engine.Analyze(command);
        stopwatch.Stop();

        if (reportResult.IsFailure)
            return SerializeAnalyzeError(requestId, reportResult.Error, stopwatch.Elapsed.TotalMilliseconds);

        HostAnalyzeResponseDto response = HostMapper.MapAnalysisReport(
            requestId,
            reportResult.Value,
            stopwatch.Elapsed.TotalMilliseconds);

        return JsonSerializer.Serialize(response, HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
    }

    public string Inspect(string requestJson)
    {
        var stopwatch = Stopwatch.StartNew();
        string requestId = TryExtractRequestId(requestJson);

        if (!TryDeserialize(requestJson, HostJsonContext.RelaxedContext.HostInspectRequestDto, out HostInspectRequestDto? request, out Error? parseError) ||
            request is null)
        {
            return SerializeInspectError(requestId, parseError!);
        }

        requestId = ResolveRequestId(request.RequestId, requestId);

        if (!TryAcquireReadyEngine(request.LanguageCode, out PeroEngine? engine, out Error? stateError) || engine is null)
            return SerializeInspectError(requestId, stateError!);

        Result<LanguageCode> langResult = LanguageCode.Parse(request.LanguageCode);
        if (langResult.IsFailure)
            return SerializeInspectError(requestId, langResult.Error);

        Result<AnalysisProfile> profileResult = HostMapper.BuildAnalysisProfile(
            request.DisabledRules,
            request.DisabledCategories,
            request.SeverityOverrides,
            request.SessionIgnoredWords,
            request.LanguageOptions,
            request.MaxSuggestionsPerDiagnostic);

        if (profileResult.IsFailure)
            return SerializeInspectError(requestId, profileResult.Error);

        var command = new InspectionCommand(
            request.Text ?? string.Empty,
            langResult.Value,
            profileResult.Value);

        Result<InspectionReport> inspectResult = engine.Inspect(command);
        stopwatch.Stop();

        if (inspectResult.IsFailure)
            return SerializeInspectError(requestId, inspectResult.Error, stopwatch.Elapsed.TotalMilliseconds);

        HostInspectResponseDto response = HostMapper.MapInspectionReport(
            requestId,
            inspectResult.Value,
            stopwatch.Elapsed.TotalMilliseconds);

        return JsonSerializer.Serialize(response, HostJsonContext.RelaxedContext.HostInspectResponseDto);
    }

    public string LookupWord(string requestJson)
    {
        var stopwatch = Stopwatch.StartNew();
        string requestId = TryExtractRequestId(requestJson);

        if (!TryDeserialize(requestJson, HostJsonContext.RelaxedContext.HostLookupWordRequestDto, out HostLookupWordRequestDto? request, out Error? parseError) ||
            request is null)
        {
            return SerializeLookupError(requestId, string.Empty, string.Empty, parseError!);
        }

        requestId = ResolveRequestId(request.RequestId, requestId);

        if (!TryAcquireReadyEngine(request.LanguageCode, out PeroEngine? engine, out Error? stateError) || engine is null)
            return SerializeLookupError(requestId, request.LanguageCode, request.Word, stateError!);

        Result<LanguageCode> langResult = LanguageCode.Parse(request.LanguageCode);
        if (langResult.IsFailure)
            return SerializeLookupError(requestId, request.LanguageCode, request.Word, langResult.Error);

        Result<MorphologyLookupReport> lookupResult = engine.LookupWord(langResult.Value, request.Word ?? string.Empty);
        if (lookupResult.IsFailure)
        {
            stopwatch.Stop();
            return SerializeLookupError(
                requestId,
                langResult.Value.Value,
                request.Word ?? string.Empty,
                lookupResult.Error,
                stopwatch.Elapsed.TotalMilliseconds);
        }

        MorphologyLookupReport lookup = lookupResult.Value;
        var paradigms = new List<HostParadigmDto>();

        if (request.IncludeParadigm && lookup.Entries.Count > 0)
        {
            var seenLemmas = new HashSet<string>(StringComparer.Ordinal);
            foreach (MorphologicalEntry entry in lookup.Entries)
            {
                if (!seenLemmas.Add(entry.Lemma))
                    continue;

                Result<ParadigmReport> paradigmResult = engine.GenerateParadigm(langResult.Value, entry.Lemma);
                if (paradigmResult.IsSuccess)
                    paradigms.Add(HostMapper.MapParadigm(paradigmResult.Value));
            }
        }

        stopwatch.Stop();

        var response = new HostLookupWordResponseDto(
            requestId,
            IsSuccess: true,
            lookup.Language.Value,
            lookup.QueryWord,
            lookup.NormalizedWord,
            lookup.IsKnownInUserLexicon,
            HostMapper.MapMorphologyEntries(lookup.Entries),
            paradigms,
            stopwatch.Elapsed.TotalMilliseconds);

        return JsonSerializer.Serialize(response, HostJsonContext.RelaxedContext.HostLookupWordResponseDto);
    }

    public string GetCatalog()
    {
        if (!TryAcquireReadyEngine(_defaultLanguage.Value, out PeroEngine? engine, out Error? stateError) || engine is null)
        {
            var uninitialized = new HostCatalogResponseDto(
                IsSuccess: false,
                EngineVersion: FallbackEngineVersion,
                RegisteredLanguages: [],
                Languages: [],
                Error: HostMapper.MapError(stateError!));

            return JsonSerializer.Serialize(uninitialized, HostJsonContext.RelaxedContext.HostCatalogResponseDto);
        }

        EngineCatalog catalog = engine.GetCatalog();

        var registered = new string[catalog.RegisteredLanguages.Count];
        for (int i = 0; i < catalog.RegisteredLanguages.Count; i++)
            registered[i] = catalog.RegisteredLanguages[i].Value;

        var initialized = new HostLanguageMetadataDto[catalog.InitializedLanguages.Count];
        for (int i = 0; i < catalog.InitializedLanguages.Count; i++)
            initialized[i] = HostMapper.MapLanguageMetadata(catalog.InitializedLanguages[i]);

        var response = new HostCatalogResponseDto(
            IsSuccess: true,
            catalog.EngineVersion,
            registered,
            initialized);

        return JsonSerializer.Serialize(response, HostJsonContext.RelaxedContext.HostCatalogResponseDto);
    }

    public string UpdateUserLexicon(string requestJson)
    {
        string requestId = TryExtractRequestId(requestJson);

        if (!TryDeserialize(requestJson, HostJsonContext.RelaxedContext.HostUserLexiconRequestDto, out HostUserLexiconRequestDto? request, out Error? parseError) ||
            request is null)
        {
            return SerializeUserLexiconError(requestId, string.Empty, parseError!);
        }

        requestId = ResolveRequestId(request.RequestId, requestId);

        if (!TryAcquireReadyEngine(request.LanguageCode, out PeroEngine? engine, out Error? stateError) || engine is null)
            return SerializeUserLexiconError(requestId, request.LanguageCode, stateError!);

        Result<LanguageCode> langResult = LanguageCode.Parse(request.LanguageCode);
        if (langResult.IsFailure)
            return SerializeUserLexiconError(requestId, request.LanguageCode, langResult.Error);

        LanguageCode language = langResult.Value;
        if (!engine.IsLanguageInitialized(language))
            return SerializeUserLexiconError(requestId, language.Value, EngineErrors.LanguageNotInitialized(language.Value));

        string operation = string.IsNullOrWhiteSpace(request.Operation)
            ? "REPLACEALL"
            : request.Operation.Trim().ToUpperInvariant();

        if (operation is not ("ADD" or "REMOVE" or "CLEAR" or "REPLACEALL"))
        {
            return SerializeUserLexiconError(
                requestId,
                language.Value,
                Error.Validation("Lexicon.InvalidOperation", "Unknown user lexicon operation '{0}'.", request.Operation));
        }

        InMemoryUserLexicon lexicon = GetOrAttachUserLexicon(language, engine);
        IReadOnlyList<string> words = request.Words ?? [];

        switch (operation)
        {
            case "ADD":
                foreach (string word in words)
                {
                    if (!string.IsNullOrWhiteSpace(word))
                        lexicon.Add(word);
                }
                break;

            case "REMOVE":
                foreach (string word in words)
                {
                    if (!string.IsNullOrWhiteSpace(word))
                        lexicon.Remove(word);
                }
                break;

            case "CLEAR":
                lexicon.Clear();
                break;

            default:
                lexicon.ReplaceAll(words);
                break;
        }

        IReadOnlyCollection<string> snapshot = lexicon.Words;
        var okResponse = new HostUserLexiconResponseDto(
            requestId,
            IsSuccess: true,
            language.Value,
            snapshot.Count,
            [.. snapshot]);

        return JsonSerializer.Serialize(okResponse, HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
    }

    public void Dispose()
    {
        PeroEngine? engineToDispose;

        lock (_syncRoot)
        {
            if (_disposed)
                return;

            _disposed = true;
            engineToDispose = _engine;
            _engine = null;
            _initializationTask = null;
            _userLexicons.Clear();
        }

        engineToDispose?.Dispose();
    }

    private async Task<string> ExecuteInitializeAsync(string? optionsJson)
    {
        var stopwatch = Stopwatch.StartNew();

        HostInitializeRequestDto? options = null;
        if (!string.IsNullOrWhiteSpace(optionsJson))
        {
            if (!TryDeserialize(optionsJson, HostJsonContext.RelaxedContext.HostInitializeRequestDto, out HostInitializeRequestDto? parsed, out Error? parseError) ||
                parsed is null)
            {
                ResetFailedInitTask();
                return SerializeInitError(FallbackEngineVersion, parseError!);
            }

            options = parsed;
        }

        if (options is not null)
            _logger.SetDebugEnabled(options.EnableDebugLogging);

        var engine = new PeroEngine(_logger);
        try
        {
            ILanguagePack pack = _languagePackFactory();
            Result regResult = engine.RegisterLanguagePack(pack);
            if (regResult.IsFailure)
            {
                engine.Dispose();
                ResetFailedInitTask();
                return SerializeInitError(engine.EngineVersion, regResult.Error);
            }

            IResourceProvider resourceProvider = _resourceProviderFactory();
            Result<LanguageInitializationReport> initResult = await engine.InitializeLanguageAsync(
                pack.Code,
                resourceProvider).ConfigureAwait(false);

            if (initResult.IsFailure)
            {
                engine.Dispose();
                ResetFailedInitTask();
                return SerializeInitError(engine.EngineVersion, initResult.Error);
            }

            PeroEngine? previousEngine = null;
            lock (_syncRoot)
            {
                if (_disposed)
                {
                    engine.Dispose();
                    _initializationTask = null;
                    return SerializeInitError(engine.EngineVersion, EngineErrors.EngineDisposed());
                }

                previousEngine = _engine;
                _engine = engine;
                _userLexicons.Clear();

                var userLexicon = new InMemoryUserLexicon();
                if (options?.UserLexiconWords is { Count: > 0 })
                    userLexicon.ReplaceAll(options.UserLexiconWords);

                _userLexicons[pack.Code] = userLexicon;
                engine.ConfigureUserLexicon(pack.Code, userLexicon);
            }

            previousEngine?.Dispose();
            stopwatch.Stop();

            LanguageInitializationReport report = initResult.Value;
            var response = new HostInitializeResponseDto(
                IsSuccess: true,
                engine.EngineVersion,
                HostMapper.MapLanguageMetadata(report.Metadata),
                HostMapper.MapWarnings(report.Warnings),
                stopwatch.Elapsed.TotalMilliseconds);

            return JsonSerializer.Serialize(response, HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        }
        catch
        {
            engine.Dispose();
            ResetFailedInitTask();
            throw;
        }
    }

    private void ApplyInitializationOptions(string optionsJson)
    {
        if (!TryDeserialize(optionsJson, HostJsonContext.RelaxedContext.HostInitializeRequestDto, out HostInitializeRequestDto? parsed, out _) ||
            parsed is null)
        {
            return;
        }

        _logger.SetDebugEnabled(parsed.EnableDebugLogging);

        if (parsed.UserLexiconWords is not null && _engine is not null)
        {
            InMemoryUserLexicon lexicon = GetOrAttachUserLexicon(_defaultLanguage, _engine);
            lexicon.ReplaceAll(parsed.UserLexiconWords);
        }
    }

    private bool TryAcquireReadyEngine(
        string? requestedLanguage,
        out PeroEngine? engine,
        out Error? error)
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                engine = null;
                error = EngineErrors.EngineDisposed();
                return false;
            }

            if (_engine is null)
            {
                engine = null;
                error = EngineErrors.LanguageNotInitialized(
                    string.IsNullOrWhiteSpace(requestedLanguage) ? _defaultLanguage.Value : requestedLanguage);
                return false;
            }

            engine = _engine;
            error = null;
            return true;
        }
    }

    private InMemoryUserLexicon GetOrAttachUserLexicon(LanguageCode language, PeroEngine engine)
    {
        lock (_syncRoot)
        {
            if (!_userLexicons.TryGetValue(language, out InMemoryUserLexicon? lexicon))
            {
                lexicon = new InMemoryUserLexicon();
                _userLexicons[language] = lexicon;
                engine.ConfigureUserLexicon(language, lexicon);
            }

            return lexicon;
        }
    }

    private void ResetFailedInitTask()
    {
        lock (_syncRoot)
            _initializationTask = null;
    }

    private static bool TryDeserialize<T>(
        string json,
        JsonTypeInfo<T> typeInfo,
        out T? value,
        out Error? error)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            value = default;
            error = Error.Validation("Transport.EmptyPayload", "JSON request payload cannot be empty.");
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize(json, typeInfo);
            if (value is null)
            {
                error = Error.Format("Transport.NullPayload", "JSON request payload deserialized to null.");
                return false;
            }

            error = null;
            return true;
        }
        catch (JsonException ex)
        {
            value = default;
            error = Error.Format("Transport.InvalidJson", "Invalid JSON payload: {0}", ex.Message);
            return false;
        }
    }

    private static string TryExtractRequestId(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
            return string.Empty;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("requestId", out JsonElement prop) &&
                prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
        }

        return string.Empty;
    }

    private static string ResolveRequestId(string? dtoRequestId, string fallbackId) =>
        !string.IsNullOrWhiteSpace(dtoRequestId) ? dtoRequestId : fallbackId;

    private static string SerializeInitError(string engineVersion, Error error)
    {
        var dto = new HostInitializeResponseDto(
            IsSuccess: false,
            engineVersion,
            Error: HostMapper.MapError(error));

        return JsonSerializer.Serialize(dto, HostJsonContext.RelaxedContext.HostInitializeResponseDto);
    }

    private static string SerializeAnalyzeError(string requestId, Error error, double? elapsedMs = null)
    {
        var dto = new HostAnalyzeResponseDto(
            requestId,
            IsSuccess: false,
            Diagnostics: [],
            ProcessingTimeMs: elapsedMs,
            Error: HostMapper.MapError(error));

        return JsonSerializer.Serialize(dto, HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
    }

    private static string SerializeInspectError(string requestId, Error error, double? elapsedMs = null)
    {
        var dto = new HostInspectResponseDto(
            requestId,
            IsSuccess: false,
            Diagnostics: [],
            ProcessingTimeMs: elapsedMs,
            Error: HostMapper.MapError(error));

        return JsonSerializer.Serialize(dto, HostJsonContext.RelaxedContext.HostInspectResponseDto);
    }

    private static string SerializeLookupError(
        string requestId,
        string languageCode,
        string word,
        Error error,
        double? elapsedMs = null)
    {
        var dto = new HostLookupWordResponseDto(
            requestId,
            IsSuccess: false,
            languageCode,
            word,
            word,
            IsKnownInUserLexicon: false,
            Entries: [],
            Paradigms: [],
            ProcessingTimeMs: elapsedMs,
            Error: HostMapper.MapError(error));

        return JsonSerializer.Serialize(dto, HostJsonContext.RelaxedContext.HostLookupWordResponseDto);
    }

    private static string SerializeUserLexiconError(string requestId, string languageCode, Error error)
    {
        var dto = new HostUserLexiconResponseDto(
            requestId,
            IsSuccess: false,
            languageCode,
            0,
            [],
            HostMapper.MapError(error));

        return JsonSerializer.Serialize(dto, HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
    }
}
