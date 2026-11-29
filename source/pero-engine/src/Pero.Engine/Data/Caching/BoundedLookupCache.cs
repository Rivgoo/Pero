using System.Diagnostics.CodeAnalysis;
using Pero.Core.Common.Guards;

namespace Pero.Engine.Data.Caching;

/// <summary>
/// Thread-safe, fixed-capacity two-generation rotating lookup cache.
/// Prevents unbounded linear-memory growth in WASM and long-lived host processes.
/// </summary>
public sealed class BoundedLookupCache<TKey, TValue> where TKey : notnull
{
    private readonly int _maxEntriesPerGeneration;
    private readonly IEqualityComparer<TKey> _comparer;
    private readonly Lock _syncRoot = new();

    private Dictionary<TKey, TValue> _current;
    private Dictionary<TKey, TValue> _previous;
    private long _hits;
    private long _misses;

    public BoundedLookupCache(int maxEntriesPerGeneration, IEqualityComparer<TKey>? comparer = null)
    {
        Guard.Positive(maxEntriesPerGeneration);

        _maxEntriesPerGeneration = maxEntriesPerGeneration;
        _comparer = comparer ?? EqualityComparer<TKey>.Default;
        _current = new Dictionary<TKey, TValue>(_comparer);
        _previous = new Dictionary<TKey, TValue>(_comparer);
    }

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (key is null)
            throw new ArgumentNullException(nameof(key));

        lock (_syncRoot)
        {
            if (_current.TryGetValue(key, out value))
            {
                _hits++;
                return true;
            }

            if (_previous.TryGetValue(key, out value))
            {
                PromoteToCurrentLocked(key, value);
                _hits++;
                return true;
            }

            _misses++;
            value = default;
            return false;
        }
    }

    public void Set(TKey key, TValue value)
    {
        if (key is null)
            throw new ArgumentNullException(nameof(key));

        lock (_syncRoot)
            InsertOrRotateLocked(key, value);
    }

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> valueFactory)
    {
        if (key is null)
            throw new ArgumentNullException(nameof(key));

        ArgumentNullException.ThrowIfNull(valueFactory);

        if (TryGetValue(key, out TValue? existing))
            return existing;

        TValue created = valueFactory(key);

        lock (_syncRoot)
        {
            if (_current.TryGetValue(key, out TValue? raceWinner))
                return raceWinner;

            InsertOrRotateLocked(key, created);
            return created;
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            _current.Clear();
            _previous.Clear();
            _hits = 0;
            _misses = 0;
        }
    }

    public CacheStatistics CreateStatistics()
    {
        lock (_syncRoot)
            return new CacheStatistics(_hits, _misses, _current.Count, _previous.Count, _maxEntriesPerGeneration);
    }

    private void PromoteToCurrentLocked(TKey key, TValue value)
    {
        if (_current.Count >= _maxEntriesPerGeneration)
            RotateLocked();

        _current[key] = value;
    }

    private void InsertOrRotateLocked(TKey key, TValue value)
    {
        if (!_current.ContainsKey(key) && _current.Count >= _maxEntriesPerGeneration)
            RotateLocked();

        _current[key] = value;
    }

    private void RotateLocked()
    {
        _previous = _current;
        _current = new Dictionary<TKey, TValue>(_comparer);
    }
}
