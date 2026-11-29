using Pero.Core.Common.Guards;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Incremental minimal acyclic finite-state transducer (DAWG) builder requiring sorted ordinal keys.
/// Freezes minimized nodes immediately to keep build-time heap consumption compact.
/// </summary>
public sealed class DawgBuilder<TPayload>
    where TPayload : IEquatable<TPayload>
{
    private readonly FstNode<TPayload> _root = new();
    private readonly List<(FstNode<TPayload> Node, char IncomingChar)> _uncheckedNodes = [];
    private readonly Dictionary<FstNode<TPayload>, FstNode<TPayload>> _minimizedNodes = [];
    private readonly Func<TPayload, TPayload, TPayload> _mergeFunc;
    private string _previousWord = string.Empty;

    public DawgBuilder(Func<TPayload, TPayload, TPayload> mergeFunc, int expectedMinimizedCapacity = 0)
    {
        Guard.NotNull(mergeFunc);

        _mergeFunc = mergeFunc;
        if (expectedMinimizedCapacity > 0)
            _minimizedNodes = new Dictionary<FstNode<TPayload>, FstNode<TPayload>>(expectedMinimizedCapacity);

        _uncheckedNodes.Add((_root, '\0'));
    }

    public void Insert(string word, TPayload payload)
    {
        ArgumentException.ThrowIfNullOrEmpty(word);
        ArgumentNullException.ThrowIfNull(payload);

        if (string.CompareOrdinal(word, _previousWord) < 0)
            throw new InvalidOperationException("Words must be inserted in strict ascending ordinal order.");

        int commonPrefix = 0;
        int minLength = Math.Min(word.Length, _previousWord.Length);
        while (commonPrefix < minLength && word[commonPrefix] == _previousWord[commonPrefix])
            commonPrefix++;

        Minimize(commonPrefix);

        for (int i = commonPrefix; i < word.Length; i++)
        {
            char transitionChar = word[i];
            var newNode = new FstNode<TPayload>();
            FstNode<TPayload> parent = _uncheckedNodes[^1].Node;
            parent.SetOrAppendArc(transitionChar, newNode);
            _uncheckedNodes.Add((newNode, transitionChar));
        }

        FstNode<TPayload> lastNode = _uncheckedNodes[^1].Node;
        if (lastNode.IsFinal && lastNode.Payload is not null)
        {
            lastNode.Payload = _mergeFunc(lastNode.Payload, payload);
        }
        else
        {
            lastNode.IsFinal = true;
            lastNode.Payload = payload;
        }

        _previousWord = word;
    }

    public FstNode<TPayload> Finish()
    {
        Minimize(0);
        _root.FreezeArcs();
        _uncheckedNodes.Clear();
        _minimizedNodes.Clear();
        _minimizedNodes.TrimExcess();
        return _root;
    }

    private void Minimize(int downTo)
    {
        for (int i = _uncheckedNodes.Count - 1; i > downTo; i--)
        {
            (FstNode<TPayload> child, char transitionChar) = _uncheckedNodes[i];
            FstNode<TPayload> parent = _uncheckedNodes[i - 1].Node;

            child.FreezeArcs();

            if (_minimizedNodes.TryGetValue(child, out FstNode<TPayload>? existingNode))
                parent.ReplaceLastArcTarget(transitionChar, existingNode);
            else
                _minimizedNodes.Add(child, child);

            _uncheckedNodes.RemoveAt(i);
        }
    }
}
