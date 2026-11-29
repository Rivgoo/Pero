using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;

namespace Pero.Languages.Uk_UA.Rules.Grammar;

public sealed class DuplicationAnalyzer : BaseSentenceAnalyzer
{
    private readonly FrozenSet<string> _validReduplications;

    public DuplicationAnalyzer(FrozenSet<string> validReduplications)
    {
        ArgumentNullException.ThrowIfNull(validReduplications);
        _validReduplications = validReduplications;
    }

    public override string Name => "Duplication";

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.DuplicationPhraseId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.DuplicationWordId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        int skipUntilIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntilIndex || tokens[i].Kind != TokenKind.Word)
                continue;

            int phraseConsumed = CheckPhraseDuplication(tokens, i, collector);
            if (phraseConsumed > 0)
            {
                skipUntilIndex = i + phraseConsumed - 1;
                continue;
            }

            int wordConsumed = CheckWordDuplication(tokens, i, collector);
            if (wordConsumed > 0)
                skipUntilIndex = i + wordConsumed - 1;
        }
    }

    private int CheckPhraseDuplication(IReadOnlyList<Token> tokens, int startIndex, IDiagnosticCollector collector)
    {
        var (t2, idx2) = GetNextSignificant(tokens, startIndex);
        if (t2 is not { Kind: TokenKind.Word })
            return 0;

        var (t3, idx3) = GetNextSignificant(tokens, idx2);
        if (t3 is not { Kind: TokenKind.Word })
            return 0;

        var (t4, idx4) = GetNextSignificant(tokens, idx3);
        if (t4 is not { Kind: TokenKind.Word })
            return 0;

        Token t1 = tokens[startIndex];
        if (!string.Equals(t1.NormalizedText, t3.NormalizedText, StringComparison.Ordinal) ||
            !string.Equals(t2.NormalizedText, t4.NormalizedText, StringComparison.Ordinal))
        {
            return 0;
        }

        int consumed = idx4 - startIndex + 1;
        Token[] firstPhrase = SliceTokens(tokens, startIndex, idx2 - startIndex + 1);
        Token[] fullChunk = SliceTokens(tokens, startIndex, consumed);
        string suggestion = DiagnosticFactory.ExtractOriginalText(firstPhrase);

        ReportReplacement(collector, fullChunk, UkrainianRuleCatalog.DuplicationPhraseId, suggestion);
        return consumed;
    }

    private int CheckWordDuplication(IReadOnlyList<Token> tokens, int startIndex, IDiagnosticCollector collector)
    {
        Token t1 = tokens[startIndex];
        var (t2, idx2) = GetNextSignificant(tokens, startIndex);

        if (t2 is not { Kind: TokenKind.Word })
            return 0;

        if (!string.Equals(t1.NormalizedText, t2.NormalizedText, StringComparison.Ordinal))
            return 0;

        if (_validReduplications.Contains(t1.NormalizedText) || t1.Text.Length <= 1)
            return 0;

        int consumed = idx2 - startIndex + 1;
        Token[] chunk = SliceTokens(tokens, startIndex, consumed);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.DuplicationWordId, t1.Text);
        return consumed;
    }

    private static (Token? Token, int Index) GetNextSignificant(IReadOnlyList<Token> tokens, int currentIndex)
    {
        for (int i = currentIndex + 1; i < tokens.Count; i++)
        {
            if (tokens[i].IsSignificant)
                return (tokens[i], i);
        }

        return (null, -1);
    }

    private static Token[] SliceTokens(IReadOnlyList<Token> tokens, int start, int count)
    {
        var slice = new Token[count];
        for (int i = 0; i < count; i++)
            slice[i] = tokens[start + i];

        return slice;
    }
}
