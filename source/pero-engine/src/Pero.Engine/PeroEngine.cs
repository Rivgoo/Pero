using System.Text.Json;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Resources;
using Pero.Engine.Runtime;

namespace Pero.Engine;

/// <summary>
/// Host-agnostic implementation of <see cref="IPeroEngine"/> coordinating language lifecycle,
/// thread-safe pipeline execution, incremental document sessions, inspection diagnostics,
/// morphological lookups, and user exceptions.
/// </summary>
public sealed class PeroEngine : IPeroEngine
{
    private readonly LanguageRuntimeRegistry _registry = new();
    private readonly IPeroLogger _logger;
    private int _disposed;

    public PeroEngine(IPeroLogger? logger = null)
    {
        _logger = logger ?? NullPeroLogger.Instance;
        EngineVersion = typeof(PeroEngine).Assembly.GetName().Version?.ToString(3) ?? "2.0.0";
    }

    public string EngineVersion { get; }

    public Result RegisterLanguagePack(ILanguagePack languagePack)
    {
        ArgumentNullException.ThrowIfNull(languagePack);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        return _registry.RegisterPack(languagePack);
    }

    public async Task<Result<LanguageInitializationReport>> InitializeLanguageAsync(
        LanguageCode language,
        IResourceProvider resourceProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resourceProvider);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        if (!_registry.TryGetPackAndLock(language, out ILanguagePack? pack, out SemaphoreSlim? initLock) ||
            pack is null ||
            initLock is null)
        {
            return EngineErrors.LanguageNotSupported(language.Value);
        }

        if (_registry.TryGetRuntime(language, out ILanguageRuntime? fastExisting) && fastExisting is not null)
        {
            return Result<LanguageInitializationReport>.Ok(
                new LanguageInitializationReport(fastExisting.Metadata, fastExisting.InitializationWarnings));
        }

        try
        {
            await initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return EngineErrors.EngineDisposed();
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }

        try
        {
            if (Volatile.Read(ref _disposed) != 0)
                return EngineErrors.EngineDisposed();

            if (_registry.TryGetRuntime(language, out ILanguageRuntime? existing) && existing is not null)
            {
                return Result<LanguageInitializationReport>.Ok(
                    new LanguageInitializationReport(existing.Metadata, existing.InitializationWarnings));
            }

            Result<ILanguageRuntime> buildResult = await pack.BuildRuntimeAsync(
                resourceProvider,
                _logger,
                cancellationToken).ConfigureAwait(false);

            if (buildResult.IsFailure)
            {
                _logger.Log(
                    PeroLogLevel.Error,
                    nameof(PeroEngine),
                    buildResult.Error.Code,
                    $"Failed to initialize language '{language.Value}': {buildResult.Error.Description}");

                return buildResult.ToFailure<LanguageInitializationReport>();
            }

            ILanguageRuntime runtime = buildResult.Value;
            _registry.StoreRuntime(language, runtime);

            foreach (Core.Diagnostics.EngineWarning warning in runtime.InitializationWarnings)
            {
                _logger.Log(
                    PeroLogLevel.Warning,
                    warning.Component ?? nameof(PeroEngine),
                    warning.Code,
                    warning.Message);
            }

            _logger.Log(
                PeroLogLevel.Information,
                nameof(PeroEngine),
                "Language.Initialized",
                $"Initialized language '{language.Value}' ({runtime.Metadata.Lexicon.EntryCount:N0} forms).");

            return Result<LanguageInitializationReport>.Ok(
                new LanguageInitializationReport(runtime.Metadata, runtime.InitializationWarnings));
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (JsonException ex)
        {
            _logger.Log(PeroLogLevel.Error, nameof(PeroEngine), "Language.AssetParseError", ex.Message, ex);
            return EngineErrors.InvalidAssetSchema(language.Value, ex.Message);
        }
        catch (IOException ex)
        {
            _logger.Log(PeroLogLevel.Error, nameof(PeroEngine), "Language.IoFailure", ex.Message, ex);
            return EngineErrors.ResourceReadFailed(language.Value, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.Log(PeroLogLevel.Error, nameof(PeroEngine), "Language.InitInvalidState", ex.Message, ex);
            return EngineErrors.InternalFailure(ex.Message);
        }
        finally
        {
            try
            {
                initLock.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    public bool IsLanguageInitialized(LanguageCode language) =>
        Volatile.Read(ref _disposed) == 0 && _registry.IsInitialized(language);

    public Result<AnalysisReport> Analyze(
        AnalysisCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        Result<ILanguageRuntime> runtimeResult = _registry.GetInitializedRuntime(command.Language);
        if (runtimeResult.IsFailure)
            return runtimeResult.ToFailure<AnalysisReport>();

        IUserLexicon? userLexicon = _registry.GetUserLexicon(command.Language);
        return runtimeResult.Value.ExecuteAnalysis(command, userLexicon, _logger, cancellationToken);
    }

    public Result<IncrementalAnalysisReport> AnalyzeIncremental(
        IncrementalAnalysisCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        Result<ILanguageRuntime> runtimeResult = _registry.GetInitializedRuntime(command.Language);
        if (runtimeResult.IsFailure)
            return runtimeResult.ToFailure<IncrementalAnalysisReport>();

        IUserLexicon? userLexicon = _registry.GetUserLexicon(command.Language);
        return runtimeResult.Value.ExecuteIncrementalAnalysis(command, userLexicon, _logger, cancellationToken);
    }

    public Result<InspectionReport> Inspect(
        InspectionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        Result<ILanguageRuntime> runtimeResult = _registry.GetInitializedRuntime(command.Language);
        if (runtimeResult.IsFailure)
            return runtimeResult.ToFailure<InspectionReport>();

        IUserLexicon? userLexicon = _registry.GetUserLexicon(command.Language);
        return runtimeResult.Value.ExecuteInspection(command, userLexicon, _logger, cancellationToken);
    }

    public Result<MorphologyLookupReport> LookupWord(LanguageCode language, string word)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        Result<ILanguageRuntime> runtimeResult = _registry.GetInitializedRuntime(language);
        if (runtimeResult.IsFailure)
            return runtimeResult.ToFailure<MorphologyLookupReport>();

        if (string.IsNullOrWhiteSpace(word))
            return Error.Validation("Lexicon.EmptyWord", "Lookup word cannot be empty or whitespace.");

        IUserLexicon? userLexicon = _registry.GetUserLexicon(language);
        bool isKnownInUserLexicon = userLexicon is not null && userLexicon.Contains(word.Trim().AsSpan());

        Result<MorphologyLookupReport> lookupResult = runtimeResult.Value.LookupWord(word);
        if (lookupResult.IsSuccess)
            return Result<MorphologyLookupReport>.Ok(lookupResult.Value with { IsKnownInUserLexicon = isKnownInUserLexicon });

        if (isKnownInUserLexicon && lookupResult.Error.ErrorType == ErrorType.NotFound)
        {
            string trimmed = word.Trim();
            return Result<MorphologyLookupReport>.Ok(new MorphologyLookupReport(
                language,
                trimmed,
                trimmed,
                IsKnownInUserLexicon: true,
                Entries: []));
        }

        return lookupResult;
    }

    public Result<ParadigmReport> GenerateParadigm(LanguageCode language, string lemma)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        Result<ILanguageRuntime> runtimeResult = _registry.GetInitializedRuntime(language);
        if (runtimeResult.IsFailure)
            return runtimeResult.ToFailure<ParadigmReport>();

        return runtimeResult.Value.GenerateParadigm(lemma);
    }

    public EngineCatalog GetCatalog() => _registry.CreateCatalog(EngineVersion);

    public Result ConfigureUserLexicon(LanguageCode language, IUserLexicon userLexicon)
    {
        ArgumentNullException.ThrowIfNull(userLexicon);

        if (Volatile.Read(ref _disposed) != 0)
            return EngineErrors.EngineDisposed();

        return _registry.ConfigureUserLexicon(language, userLexicon);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _registry.Dispose();
    }
}
