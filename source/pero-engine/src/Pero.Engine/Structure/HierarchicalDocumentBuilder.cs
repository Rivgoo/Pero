using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Structure;

/// <summary>
/// Groups a flat token stream into a two-level hierarchy (<see cref="Paragraph"/> -> <see cref="Sentence"/>)
/// distinguishing hard paragraph breaks (blank lines, list items, terminal line ends) from soft line wraps.
/// </summary>
public sealed class HierarchicalDocumentBuilder : IDocumentStructureBuilder
{
    private readonly StructuralBreakOptions _options;
    private readonly IReadOnlyList<ISentenceBoundaryRule> _rules;

    public HierarchicalDocumentBuilder(
        StructuralBreakOptions options,
        IEnumerable<ISentenceBoundaryRule> boundaryRules)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(boundaryRules);

        _options = options;
        _rules = boundaryRules.ToArray();
    }

    internal StructuralBreakOptions Options => _options;

    public AnalyzedDocument Build(
        SourceText sourceText,
        string normalizedText,
        SourceMap sourceMap,
        IReadOnlyList<Token> tokens,
        IReadOnlyList<TextFragment> fragments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(normalizedText);
        ArgumentNullException.ThrowIfNull(sourceMap);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(fragments);

        var indexedTokens = new Token[tokens.Count];
        var sentences = new List<Sentence>();
        var paragraphs = new List<Paragraph>();

        int currentSentenceTokenStart = 0;
        int currentParagraphTokenStart = 0;
        int currentParagraphSentenceStart = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int currentSentenceIdx = sentences.Count;
            indexedTokens[i] = tokens[i].WithIndices(i, currentSentenceIdx);

            Token token = tokens[i];

            if (token.Kind == TokenKind.NewLine)
            {
                if (IsHardParagraphBreak(tokens, i) &&
                    HasSignificantTokens(tokens, currentSentenceTokenStart, i))
                {
                    FlushSentence(
                        indexedTokens,
                        sentences,
                        paragraphs.Count,
                        ref currentSentenceTokenStart,
                        i + 1);

                    FlushParagraph(
                        indexedTokens,
                        sentences,
                        paragraphs,
                        ref currentParagraphSentenceStart,
                        ref currentParagraphTokenStart,
                        i + 1);
                }

                continue;
            }

            if (!IsPotentialTerminator(token))
                continue;

            if (ShouldBreakSentence(tokens, i))
            {
                int absorbedEnd = AbsorbClosingPunctuation(tokens, i);
                for (int extra = i + 1; extra <= absorbedEnd; extra++)
                    indexedTokens[extra] = tokens[extra].WithIndices(extra, currentSentenceIdx);

                i = absorbedEnd;

                if (_options.BreakParagraphAfterColonOrTerminatorNewLine &&
                    TryFindTrailingNewLineAfterWhitespace(tokens, absorbedEnd + 1, out int nlIndex))
                {
                    for (int extra = absorbedEnd + 1; extra <= nlIndex; extra++)
                        indexedTokens[extra] = tokens[extra].WithIndices(extra, currentSentenceIdx);

                    i = nlIndex;

                    FlushSentence(
                        indexedTokens,
                        sentences,
                        paragraphs.Count,
                        ref currentSentenceTokenStart,
                        nlIndex + 1);

                    FlushParagraph(
                        indexedTokens,
                        sentences,
                        paragraphs,
                        ref currentParagraphSentenceStart,
                        ref currentParagraphTokenStart,
                        nlIndex + 1);
                }
                else
                {
                    FlushSentence(
                        indexedTokens,
                        sentences,
                        paragraphs.Count,
                        ref currentSentenceTokenStart,
                        absorbedEnd + 1);
                }
            }
        }

        if (currentSentenceTokenStart < indexedTokens.Length)
        {
            FlushSentence(
                indexedTokens,
                sentences,
                paragraphs.Count,
                ref currentSentenceTokenStart,
                indexedTokens.Length);
        }

        if (currentParagraphSentenceStart < sentences.Count || currentParagraphTokenStart < indexedTokens.Length)
        {
            FlushParagraph(
                indexedTokens,
                sentences,
                paragraphs,
                ref currentParagraphSentenceStart,
                ref currentParagraphTokenStart,
                indexedTokens.Length);
        }

        var annotations = new AnnotationStore();
        annotations.SetLayer<IProtectedSpanLayer>(new ProtectedSpanLayer(fragments));

        return new AnalyzedDocument(
            sourceText,
            normalizedText,
            sourceMap,
            indexedTokens,
            paragraphs,
            sentences,
            annotations);
    }

    private bool ShouldBreakSentence(IReadOnlyList<Token> tokens, int currentIndex)
    {
        foreach (ISentenceBoundaryRule rule in _rules)
        {
            SentenceBoundaryDecision decision = rule.Check(tokens, currentIndex);
            if (decision == SentenceBoundaryDecision.Break)
                return true;
            if (decision == SentenceBoundaryDecision.DoNotBreak)
                return false;
        }

        return true;
    }

    private bool IsPotentialTerminator(Token token) =>
        token.Kind == TokenKind.Punctuation && _options.Terminators.Contains(token.Text);

    private bool IsHardParagraphBreak(IReadOnlyList<Token> tokens, int newLineIndex)
    {
        if (_options.BreakParagraphOnBlankLine)
        {
            for (int lookahead = newLineIndex + 1; lookahead < tokens.Count; lookahead++)
            {
                if (tokens[lookahead].Kind == TokenKind.NewLine)
                    return true;
                if (tokens[lookahead].Kind != TokenKind.Whitespace)
                    break;
            }
        }

        (Token? prevSig, _) = tokens.GetPreviousSignificantWithIndex(newLineIndex);
        if (_options.BreakParagraphAfterColonOrTerminatorNewLine && prevSig is not null)
        {
            if (prevSig.Kind == TokenKind.Punctuation &&
                (prevSig.Text == ":" || _options.Terminators.Contains(prevSig.Text)))
            {
                return true;
            }
        }

        if (_options.BreakParagraphBeforeListMarker && StartsWithListMarker(tokens, newLineIndex + 1))
            return true;

        return false;
    }

    private static bool TryFindTrailingNewLineAfterWhitespace(
        IReadOnlyList<Token> tokens,
        int startIndex,
        out int newLineIndex)
    {
        int cursor = startIndex;
        while (cursor < tokens.Count && tokens[cursor].Kind == TokenKind.Whitespace)
            cursor++;

        if (cursor < tokens.Count && tokens[cursor].Kind == TokenKind.NewLine)
        {
            newLineIndex = cursor;
            return true;
        }

        newLineIndex = -1;
        return false;
    }

    private static bool StartsWithListMarker(IReadOnlyList<Token> tokens, int startIndex)
    {
        int i = startIndex;
        while (i < tokens.Count && tokens[i].Kind == TokenKind.Whitespace)
            i++;

        if (i >= tokens.Count)
            return false;

        Token first = tokens[i];
        if (first.Text is "-" or "•" or "*" or "—")
            return i + 1 < tokens.Count && tokens[i + 1].Kind == TokenKind.Whitespace;

        if (first.Kind == TokenKind.Number && i + 1 < tokens.Count)
        {
            Token next = tokens[i + 1];
            if (next.Kind == TokenKind.Punctuation && next.Text is "." or ")")
                return true;
        }

        if (first.Kind == TokenKind.Word && first.Text.Length == 1 && i + 1 < tokens.Count)
        {
            Token next = tokens[i + 1];
            if (next.Kind == TokenKind.Punctuation && next.Text == ")")
                return true;
        }

        return false;
    }

    private int AbsorbClosingPunctuation(IReadOnlyList<Token> tokens, int currentIndex)
    {
        int lookahead = currentIndex + 1;
        while (lookahead < tokens.Count)
        {
            Token next = tokens[lookahead];
            if (next.IsWhitespaceOrNewLine)
                break;

            if (_options.ClosingPunctuation.Contains(next.Text) || _options.Terminators.Contains(next.Text))
                lookahead++;
            else
                break;
        }

        return lookahead - 1;
    }

    private static bool HasSignificantTokens(IReadOnlyList<Token> tokens, int startInclusive, int endExclusive)
    {
        for (int i = startInclusive; i < endExclusive; i++)
        {
            if (tokens[i].Kind is TokenKind.Word or TokenKind.Number or TokenKind.ProtectedEntity)
                return true;
        }

        return false;
    }

    private static void FlushSentence(
        IReadOnlyList<Token> documentTokens,
        List<Sentence> sentences,
        int paragraphIndex,
        ref int tokenStart,
        int tokenEndExclusive)
    {
        int count = tokenEndExclusive - tokenStart;
        if (count <= 0)
            return;

        sentences.Add(new Sentence(sentences.Count, paragraphIndex, documentTokens, tokenStart, count));
        tokenStart = tokenEndExclusive;
    }

    private static void FlushParagraph(
        IReadOnlyList<Token> documentTokens,
        List<Sentence> sentences,
        List<Paragraph> paragraphs,
        ref int sentenceStart,
        ref int tokenStart,
        int tokenEndExclusive)
    {
        int sentenceCount = sentences.Count - sentenceStart;
        int tokenCount = tokenEndExclusive - tokenStart;

        if (sentenceCount <= 0 && tokenCount <= 0)
            return;

        paragraphs.Add(new Paragraph(
            paragraphs.Count,
            sentences,
            sentenceStart,
            sentenceCount,
            documentTokens,
            tokenStart,
            tokenCount));

        sentenceStart = sentences.Count;
        tokenStart = tokenEndExclusive;
    }

    private sealed class ProtectedSpanLayer : IProtectedSpanLayer
    {
        public ProtectedSpanLayer(IReadOnlyList<TextFragment> fragments)
        {
            var protectedOnly = new List<TextFragment>();
            foreach (TextFragment fragment in fragments)
            {
                if (fragment.Kind == FragmentKind.ProtectedEntity)
                    protectedOnly.Add(fragment);
            }

            ProtectedFragments = protectedOnly;
        }

        public string LayerId => "pero.protected-spans";
        public IReadOnlyList<TextFragment> ProtectedFragments { get; }
    }
}
