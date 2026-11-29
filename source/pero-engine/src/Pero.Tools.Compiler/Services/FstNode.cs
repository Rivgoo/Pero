using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Minimizable DAWG trie node storing active arcs in a small list during insertion and freezing them
/// into a compact, <see cref="char"/>-sorted array upon minimization (zero-byte shared array for leaf nodes).
/// </summary>
public sealed class FstNode<TPayload> : IEquatable<FstNode<TPayload>>
    where TPayload : IEquatable<TPayload>
{
    private List<FstArc<TPayload>>? _mutableArcs;
    private FstArc<TPayload>[]? _frozenArcs;

    public bool IsFinal { get; set; }
    public TPayload? Payload { get; set; }
    public byte MaxFrequencyInSubtree { get; set; }
    public bool IsFrozen => _frozenArcs is not null;

    public int ArcCount => _frozenArcs?.Length ?? _mutableArcs?.Count ?? 0;

    public ReadOnlySpan<FstArc<TPayload>> GetArcsSpan()
    {
        if (_frozenArcs is not null)
            return _frozenArcs;

        return _mutableArcs is not null
            ? CollectionsMarshal.AsSpan(_mutableArcs)
            : [];
    }

    public void SetOrAppendArc(char key, FstNode<TPayload> target)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (_frozenArcs is not null)
            throw new InvalidOperationException("Cannot mutate arcs on a frozen FST node.");

        _mutableArcs ??= new List<FstArc<TPayload>>(2);

        int count = _mutableArcs.Count;
        if (count == 0 || key > _mutableArcs[count - 1].Key)
        {
            _mutableArcs.Add(new FstArc<TPayload>(key, target));
            return;
        }

        if (_mutableArcs[count - 1].Key == key)
        {
            _mutableArcs[count - 1] = new FstArc<TPayload>(key, target);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            char existingKey = _mutableArcs[i].Key;
            if (existingKey == key)
            {
                _mutableArcs[i] = new FstArc<TPayload>(key, target);
                return;
            }

            if (existingKey > key)
            {
                _mutableArcs.Insert(i, new FstArc<TPayload>(key, target));
                return;
            }
        }
    }

    internal void ReplaceLastArcTarget(char expectedKey, FstNode<TPayload> minimizedTarget)
    {
        if (_frozenArcs is not null)
            throw new InvalidOperationException("Cannot replace arc target on a frozen FST node.");

        if (_mutableArcs is null || _mutableArcs.Count == 0)
            throw new InvalidOperationException("Cannot replace arc on an empty FST node.");

        int lastIdx = _mutableArcs.Count - 1;
        if (_mutableArcs[lastIdx].Key == expectedKey)
        {
            _mutableArcs[lastIdx] = new FstArc<TPayload>(expectedKey, minimizedTarget);
            return;
        }

        for (int i = 0; i < _mutableArcs.Count; i++)
        {
            if (_mutableArcs[i].Key == expectedKey)
            {
                _mutableArcs[i] = new FstArc<TPayload>(expectedKey, minimizedTarget);
                return;
            }
        }

        throw new KeyNotFoundException($"Transition arc '{expectedKey}' was not found on FST node.");
    }

    public void FreezeArcs()
    {
        if (_frozenArcs is not null)
            return;

        if (_mutableArcs is null || _mutableArcs.Count == 0)
        {
            _frozenArcs = [];
            _mutableArcs = null;
            return;
        }

        if (_mutableArcs.Count > 1 && !AreArcsStrictlyAscending(_mutableArcs))
            _mutableArcs.Sort(static (a, b) => a.Key.CompareTo(b.Key));

        _frozenArcs = [.. _mutableArcs];
        _mutableArcs = null;
    }

    public bool Equals(FstNode<TPayload>? other)
    {
        if (other is null)
            return false;

        if (ReferenceEquals(this, other))
            return true;

        ReadOnlySpan<FstArc<TPayload>> leftArcs = GetArcsSpan();
        ReadOnlySpan<FstArc<TPayload>> rightArcs = other.GetArcsSpan();

        if (IsFinal != other.IsFinal || leftArcs.Length != rightArcs.Length)
            return false;

        if (!EqualityComparer<TPayload?>.Default.Equals(Payload, other.Payload))
            return false;

        for (int i = 0; i < leftArcs.Length; i++)
        {
            if (leftArcs[i].Key != rightArcs[i].Key ||
                !ReferenceEquals(leftArcs[i].Target, rightArcs[i].Target))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as FstNode<TPayload>);

    public override int GetHashCode()
    {
        ReadOnlySpan<FstArc<TPayload>> arcs = GetArcsSpan();
        int arcsHash = 0;

        for (int i = 0; i < arcs.Length; i++)
            arcsHash ^= HashCode.Combine(arcs[i].Key, RuntimeHelpers.GetHashCode(arcs[i].Target));

        return HashCode.Combine(IsFinal, Payload, arcs.Length, arcsHash);
    }

    private static bool AreArcsStrictlyAscending(List<FstArc<TPayload>> arcs)
    {
        for (int i = 1; i < arcs.Count; i++)
        {
            if (arcs[i].Key <= arcs[i - 1].Key)
                return false;
        }

        return true;
    }
}
