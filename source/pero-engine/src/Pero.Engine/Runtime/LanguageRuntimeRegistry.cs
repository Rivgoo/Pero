using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;

namespace Pero.Engine.Runtime;

/// <summary>
/// Thread-safe coordinator storing registered language packs, async init gates, active runtimes, and user lexicons.
/// </summary>
internal sealed class LanguageRuntimeRegistry : IDisposable
{
    private readonly Lock _syncRoot = new();
    private readonly Dictionary<LanguageCode, ILanguagePack> _packs = [];
    private readonly Dictionary<LanguageCode, ILanguageRuntime> _runtimes = [];
    private readonly Dictionary<LanguageCode, IUserLexicon> _userLexicons = [];
    private readonly Dictionary<LanguageCode, SemaphoreSlim> _initLocks = [];
    private bool _disposed;

    public Result RegisterPack(ILanguagePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        lock (_syncRoot)
        {
            if (_disposed)
                return EngineErrors.EngineDisposed();

            if (!_packs.TryAdd(pack.Code, pack))
                return EngineErrors.DuplicateLanguagePack(pack.Code.Value);

            _initLocks[pack.Code] = new SemaphoreSlim(1, 1);
            return Result.Ok();
        }
    }

    public bool TryGetPackAndLock(
        LanguageCode language,
        out ILanguagePack? pack,
        out SemaphoreSlim? initLock)
    {
        lock (_syncRoot)
        {
            if (!_disposed &&
                _packs.TryGetValue(language, out pack) &&
                _initLocks.TryGetValue(language, out initLock))
            {
                return true;
            }

            pack = null;
            initLock = null;
            return false;
        }
    }

    public bool IsInitialized(LanguageCode language)
    {
        lock (_syncRoot)
            return !_disposed && _runtimes.ContainsKey(language);
    }

    public Result<ILanguageRuntime> GetInitializedRuntime(LanguageCode language)
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return EngineErrors.EngineDisposed();

            if (_runtimes.TryGetValue(language, out ILanguageRuntime? runtime))
                return Result<ILanguageRuntime>.Ok(runtime);

            if (_packs.ContainsKey(language))
                return EngineErrors.LanguageNotInitialized(language.Value);

            return EngineErrors.LanguageNotSupported(language.Value);
        }
    }

    public bool TryGetRuntime(LanguageCode language, out ILanguageRuntime? runtime)
    {
        lock (_syncRoot)
            return _runtimes.TryGetValue(language, out runtime) && !_disposed;
    }

    public void StoreRuntime(LanguageCode language, ILanguageRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);

        ILanguageRuntime? previous = null;
        lock (_syncRoot)
        {
            if (_disposed)
            {
                runtime.Dispose();
                return;
            }

            if (_runtimes.TryGetValue(language, out previous) && !ReferenceEquals(previous, runtime))
                _runtimes[language] = runtime;
            else if (previous is null)
                _runtimes[language] = runtime;
            else
                previous = null;
        }

        previous?.Dispose();
    }

    public Result ConfigureUserLexicon(LanguageCode language, IUserLexicon userLexicon)
    {
        ArgumentNullException.ThrowIfNull(userLexicon);

        lock (_syncRoot)
        {
            if (_disposed)
                return EngineErrors.EngineDisposed();

            if (!_packs.ContainsKey(language))
                return EngineErrors.LanguageNotSupported(language.Value);

            _userLexicons[language] = userLexicon;
            return Result.Ok();
        }
    }

    public IUserLexicon? GetUserLexicon(LanguageCode language)
    {
        lock (_syncRoot)
            return !_disposed && _userLexicons.TryGetValue(language, out IUserLexicon? lexicon) ? lexicon : null;
    }

    public EngineCatalog CreateCatalog(string engineVersion)
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return new EngineCatalog(engineVersion, [], []);

            LanguageCode[] registered = [.. _packs.Keys];
            var initialized = new LanguageMetadata[_runtimes.Count];
            int idx = 0;

            foreach (ILanguageRuntime runtime in _runtimes.Values)
                initialized[idx++] = runtime.Metadata;

            return new EngineCatalog(engineVersion, registered, initialized);
        }
    }

    public void Dispose()
    {
        ILanguageRuntime[] runtimesToDispose;
        SemaphoreSlim[] locksToDispose;

        lock (_syncRoot)
        {
            if (_disposed)
                return;

            _disposed = true;
            runtimesToDispose = [.. _runtimes.Values];
            locksToDispose = [.. _initLocks.Values];

            _runtimes.Clear();
            _packs.Clear();
            _userLexicons.Clear();
            _initLocks.Clear();
        }

        foreach (ILanguageRuntime runtime in runtimesToDispose)
            runtime.Dispose();

        foreach (SemaphoreSlim semaphore in locksToDispose)
            semaphore.Dispose();
    }
}
