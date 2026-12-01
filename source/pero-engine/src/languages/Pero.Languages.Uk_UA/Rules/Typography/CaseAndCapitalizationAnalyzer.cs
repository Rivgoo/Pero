using System.Collections.Frozen;
using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Languages.Uk_UA.Components.Lexing;

namespace Pero.Languages.Uk_UA.Rules.Typography;

/// <summary>
/// Validates inverted case (TYP-G01), sticky shift (TYP-G02), mixed internal case (TYP-G03),
/// multi-word accidental CapsLock runs (TYP-J08), and sentence-start capitalization (TYP-G04)
/// using precomputed <see cref="TokenTraits"/>, Ukrainian culture rules, and externalized brand exceptions.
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
        // TYP-J08: Multi-word accidental CapsLock run across an entire punctuated prose sentence
        if (TryDetectCapsLockSentenceRun(sentence, collector))
            return;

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
                if (!isFirstWord && IsStickyShiftTwoInitialCapitals(token.Text))
                {
                    // TYP-G02 mid-sentence sticky shift: offer both lowercase and Title Case (for proper nouns)
                    ReportFixes(
                        collector,
                        token,
                        UkrainianRuleCatalog.CaseMixedId,
                        [
                            SuggestedFix.Replace(token.Span, token.NormalizedText, 0.85f),
                            SuggestedFix.Replace(token.Span, ToCapitalized(token.Text), 0.78f)
                        ]);
                }
                else
                {
                    string suggestion = isFirstWord ? ToCapitalized(token.Text) : token.NormalizedText;
                    ReportReplacement(collector, token, UkrainianRuleCatalog.CaseMixedId, suggestion);
                }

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

    private bool TryDetectCapsLockSentenceRun(Sentence sentence, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        if (tokens.Count < 6)
            return false;

        // Require sentence terminal punctuation so standalone ALL-CAPS headings remain untouched
        Token? lastSig = null;
        for (int i = tokens.Count - 1; i >= 0; i--)
        {
            if (tokens[i].IsSignificant)
            {
                lastSig = tokens[i];
                break;
            }
        }

        if (lastSig is null || lastSig.Kind != TokenKind.Punctuation ||
            (!lastSig.Text.Contains('.') && !lastSig.Text.Contains('!') && !lastSig.Text.Contains('?')))
        {
            return false;
        }

        int wordCount = 0;
        int longUpperCyrillicCount = 0;
        int firstWordIdx = -1;
        int lastWordIdx = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            wordCount++;
            if (firstWordIdx < 0)
                firstWordIdx = i;
            lastWordIdx = i;

            if (!tok.HasTrait(TokenTraits.AllUpper) || !tok.HasTrait(TokenTraits.ContainsCyrillic))
                return false;

            if (tok.Text.Length >= 4)
                longUpperCyrillicCount++;
        }

        if (wordCount < 3 || longUpperCyrillicCount < 2 || firstWordIdx < 0 || lastWordIdx < firstWordIdx)
            return false;

        int spanCount = lastWordIdx - firstWordIdx + 1;
        var chunk = new Token[spanCount];
        var sb = new StringBuilder();
        bool capitalizedFirst = false;

        for (int k = 0; k < spanCount; k++)
        {
            Token tok = tokens[firstWordIdx + k];
            chunk[k] = tok;

            if (tok.Kind == TokenKind.Word)
            {
                if (!capitalizedFirst)
                {
                    sb.Append(ToCapitalized(tok.Text));
                    capitalizedFirst = true;
                }
                else
                {
                    sb.Append(tok.NormalizedText);
                }
            }
            else
            {
                sb.Append(tok.Text);
            }
        }

        var span = TextSpan.FromBounds(chunk[0].Span.Start, chunk[^1].Span.End);
        ReportFixes(
            collector,
            chunk,
            UkrainianRuleCatalog.CaseInvertedId,
            [SuggestedFix.Replace(span, sb.ToString(), 0.85f)],
            confidence: 0.85f);
        return true;
    }

    private static bool IsStickyShiftTwoInitialCapitals(string text)
    {
        if (text.Length < 3 || !char.IsUpper(text[0]) || !char.IsUpper(text[1]))
            return false;

        for (int i = 2; i < text.Length; i++)
        {
            if (char.IsLetter(text[i]) && !char.IsLower(text[i]))
                return false;
        }

        return true;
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
