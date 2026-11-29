namespace Pero.Core.Text;

/// <summary>
/// Immutable wrapper around the caller's exact raw UTF-16 input text.
/// </summary>
public sealed class SourceText
{
    public SourceText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    public string Value { get; }
    public int Length => Value.Length;
    public bool IsEmpty => Value.Length == 0;

    public string Slice(TextSpan span)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(span.End, Value.Length, nameof(span));

        if (span.IsEmpty)
            return string.Empty;

        if (span.Start == 0 && span.Length == Value.Length)
            return Value;

        return Value.Substring(span.Start, span.Length);
    }

    public ReadOnlySpan<char> AsSpan() => Value.AsSpan();

    public ReadOnlySpan<char> AsSpan(TextSpan span)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(span.End, Value.Length, nameof(span));
        return Value.AsSpan(span.Start, span.Length);
    }
}
