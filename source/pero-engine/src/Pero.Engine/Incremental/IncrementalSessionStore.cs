using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Engine.Pipeline;

namespace Pero.Engine.Incremental;

/// <summary>
/// Thread-safe bounded LRU store managing active <see cref="IncrementalDocumentSession"/> instances
/// so long-lived browser/editor tabs never accumulate unbounded linear memory.
/// </summary>
internal sealed class IncrementalSessionStore
{
    public const int DefaultMaxSessions = 16;

    private readonly Lock _syncRoot = new();
    private readonly int _maxSessions;
    private readonly CompiledPipeline _pipeline;
    private readonly IReadOnlyDictionary<RuleId, RuleDescriptor> _ruleCatalog;
    private readonly Dictionary<string, LinkedListNode<IncrementalDocumentSession>> _map;
    private readonly LinkedList<IncrementalDocumentSession> _lruList = new();

    public IncrementalSessionStore(
        CompiledPipeline pipeline,
        IReadOnlyDictionary<RuleId, RuleDescriptor> ruleCatalog,
        int maxSessions = DefaultMaxSessions)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(ruleCatalog);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSessions);

        _pipeline = pipeline;
        _ruleCatalog = ruleCatalog;
        _maxSessions = maxSessions;
        _map = new Dictionary<string, LinkedListNode<IncrementalDocumentSession>>(maxSessions, StringComparer.Ordinal);
    }

    public int Count
    {
        get
        {
            lock (_syncRoot)
                return _map.Count;
        }
    }

    public IncrementalDocumentSession? TryGet(string sessionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionKey);

        lock (_syncRoot)
        {
            if (!_map.TryGetValue(sessionKey, out LinkedListNode<IncrementalDocumentSession>? node))
                return null;

            _lruList.Remove(node);
            _lruList.AddFirst(node);
            return node.Value;
        }
    }

    public IncrementalDocumentSession GetOrCreate(string sessionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionKey);

        lock (_syncRoot)
        {
            if (_map.TryGetValue(sessionKey, out LinkedListNode<IncrementalDocumentSession>? existing))
            {
                _lruList.Remove(existing);
                _lruList.AddFirst(existing);
                return existing.Value;
            }

            if (_map.Count >= _maxSessions && _lruList.Last is LinkedListNode<IncrementalDocumentSession> oldest)
            {
                _lruList.RemoveLast();
                _map.Remove(oldest.Value.SessionKey);
                oldest.Value.Clear();
            }

            var created = new IncrementalDocumentSession(sessionKey, _pipeline, _ruleCatalog);
            var node = new LinkedListNode<IncrementalDocumentSession>(created);
            _lruList.AddFirst(node);
            _map[sessionKey] = node;
            return created;
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            foreach (IncrementalDocumentSession session in _lruList)
                session.Clear();

            _lruList.Clear();
            _map.Clear();
        }
    }
}
