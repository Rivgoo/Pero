namespace Pero.Core.Engine;

public sealed record DocumentStatistics(
    int RawCharacterCount,
    int NormalizedCharacterCount,
    int TokenCount,
    int WordCount,
    int SentenceCount,
    int ParagraphCount);
