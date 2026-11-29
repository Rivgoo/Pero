using Pero.Core.Document;

namespace Pero.Core.Pipeline;

/// <summary>
/// Detects a specific class of non-prose protected entities (URLs, emails, code blocks, etc.).
/// </summary>
public interface ITextFragmentDetector
{
    int Priority { get; }
    EntityKind EntityKind { get; }

    void Detect(ReadOnlySpan<char> text, ICollection<TextFragment> destination, CancellationToken cancellationToken = default);
}
