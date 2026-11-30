using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.PreTokenization.Detectors;

/// <summary>
/// Allocation-free regex detector using <see cref="SearchValues{Char}"/> SIMD pre-filtering,
/// structural signal gating, and <see cref="Regex.EnumerateMatches(ReadOnlySpan{char})"/> over spans.
/// </summary>
public class RegexFragmentDetector : ITextFragmentDetector
{
    private readonly Regex _regex;
    private readonly SearchValues<char>? _triggerChars;
    private readonly string? _requiredSubstring;
    private readonly StringComparison _substringComparison;

    public RegexFragmentDetector(
        int priority,
        EntityKind entityKind,
        Regex regex,
        SearchValues<char>? triggerChars = null,
        string? requiredSubstring = null,
        StringComparison substringComparison = StringComparison.OrdinalIgnoreCase)
    {
        ArgumentNullException.ThrowIfNull(regex);

        Priority = priority;
        EntityKind = entityKind;
        _regex = regex;
        _triggerChars = triggerChars;
        _requiredSubstring = requiredSubstring;
        _substringComparison = substringComparison;
    }

    public int Priority { get; }
    public EntityKind EntityKind { get; }

    public void Detect(ReadOnlySpan<char> text, ICollection<TextFragment> destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();

        if (text.IsEmpty)
            return;

        if (_triggerChars is not null && !text.ContainsAny(_triggerChars))
            return;

        if (_requiredSubstring is not null && text.IndexOf(_requiredSubstring.AsSpan(), _substringComparison) < 0)
            return;

        if (!HasPatternSignal(text))
            return;

        try
        {
            foreach (ValueMatch match in _regex.EnumerateMatches(text))
            {
                cancellationToken.ThrowIfCancellationRequested();

                int trimmedLength = TrimMatchLength(text, match.Index, match.Length);
                if (trimmedLength <= 0 || !ShouldAcceptMatch(text, match.Index, trimmedLength))
                    continue;

                var span = new TextSpan(match.Index, trimmedLength);
                string value = text.Slice(match.Index, trimmedLength).ToString();
                destination.Add(new TextFragment(value, FragmentKind.ProtectedEntity, span, EntityKind));
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Defensive safeguard: if an adversarial slice hits regex budget, leave remaining text as prose.
        }
    }

    protected virtual bool HasPatternSignal(ReadOnlySpan<char> text) => true;

    protected virtual int TrimMatchLength(ReadOnlySpan<char> text, int index, int length) => length;

    protected virtual bool ShouldAcceptMatch(ReadOnlySpan<char> text, int index, int length) => true;
}
