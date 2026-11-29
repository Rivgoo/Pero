using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Lexing;

namespace Pero.Languages.Uk_UA.Rules.Typography;

/// <summary>
/// Validates inverted case, mixed internal case, and sentence-start capitalization using
/// precomputed <see cref="TokenTraits"/>, Ukrainian culture rules, and externalized brand exceptions.
/// </summary>
public sealed class CaseAndCapitalizationAnalyzer : BaseSentenceAnalyzer
{
    private readonly FrozenSet<string> _brandExceptions;

    public CaseAndCapitalizationAnalyzer(FrozenSet<string> brandExceptions)
    {
        ArgumentNullException.ThrowIfNull(brandExceptions);
        _brandExceptions = brandExceptions;
    }

    public override string Name => "CaseAndCapitalization";

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.CaseSentenceStartId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.CaseMixedId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.CaseInvertedId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        bool isFirstWordFound = false;
        bool startsWithDirectContinuation = StartsWithContinuationCue(sentence, context.Document);

        foreach (Token token in sentence.Tokens)
        {
            if (token.Kind != TokenKind.Word)
                continue;

            bool isFirstWord = !isFirstWordFound;
            isFirstWordFound = true;

            if (token.Text.Length == 0)
                continue;

            bool isKnownException = _brandExceptions.Contains(token.Text);

            if (!isKnownException && token.HasTrait(TokenTraits.InvertedCase))
            {
                ReportReplacement(collector, token, UkrainianRuleCatalog.CaseInvertedId, ToCapitalized(token.Text));
                continue;
            }

            if (!isKnownException && token.HasTrait(TokenTraits.MixedCase))
            {
                string suggestion = isFirstWord ? ToCapitalized(token.Text) : token.NormalizedText;
                ReportReplacement(collector, token, UkrainianRuleCatalog.CaseMixedId, suggestion);
                continue;
            }

            if (isFirstWord &&
                !isKnownException &&
                !startsWithDirectContinuation &&
                token.HasTrait(TokenTraits.AllLower))
            {
                ReportReplacement(collector, token, UkrainianRuleCatalog.CaseSentenceStartId, ToCapitalized(token.Text));
            }
        }
    }

    private static bool StartsWithContinuationCue(Sentence sentence, AnalyzedDocument document)
    {
        foreach (Token token in sentence.Tokens)
        {
            if (token.IsWhitespaceOrNewLine)
                continue;

            if (token.Text is "—" or "–" or "..." or "…")
                return true;

            break;
        }

        int prevSentenceIdx = sentence.SentenceIndex - 1;
        if (prevSentenceIdx < 0 || prevSentenceIdx >= document.Sentences.Count)
            return false;

        Sentence prevSentence = document.Sentences[prevSentenceIdx];
        if (prevSentence.ParagraphIndex != sentence.ParagraphIndex)
            return false;

        for (int i = prevSentence.Tokens.Count - 1; i >= 0; i--)
        {
            Token tail = prevSentence.Tokens[i];
            if (!tail.IsSignificant)
                continue;

            return tail.Text is "..." or "…" or ":" or "—";
        }

        return false;
    }

    private static string ToCapitalized(string text)
    {
        string lower = text.ToLower(UkrainianLexer.UkCulture);
        return lower.Length == 0
            ? lower
            : char.ToUpper(lower[0], UkrainianLexer.UkCulture) + lower[1..];
    }
}
