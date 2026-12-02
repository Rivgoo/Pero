using Pero.Core.Document;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;

namespace Pero.Languages.Uk_UA.Components.Punctuation;

public enum ParentheticalDecision : byte
{
    Abstain = 0,
    RequireCommas = 1,
    ForbidCommas = 2
}

/// <summary>
/// Stage C: Calibrated Tier-P3 log-linear homonym disambiguator for ambiguous Ukrainian parentheticals
/// ("може", "звичайно", "правда", "однак", "проте", "до речі") with a strict abstention margin.
/// </summary>
public sealed class UkPunctuationContextScorer(NgramLanguageModel ngramModel)
{
    private const float AbstentionThreshold = 0.75f;
    private readonly NgramLanguageModel _ngramModel = ngramModel ?? throw new ArgumentNullException(nameof(ngramModel));

    public ParentheticalDecision EvaluateAmbiguousParenthetical(
        Sentence sentence,
        int tokenLocalIdx,
        IUkClauseTopologyLayer topology)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ArgumentNullException.ThrowIfNull(topology);

        IReadOnlyList<Token> tokens = sentence.Tokens;
        if ((uint)tokenLocalIdx >= (uint)tokens.Count)
            return ParentheticalDecision.Abstain;

        Token target = tokens[tokenLocalIdx];
        string norm = UkrainianWordNormalizer.NormalizeForLexicon(target.NormalizedText);

        // Hard syntactic veto: "може" followed by infinitive is a modal verb, never a parenthetical!
        if (norm == "може" && IsFollowedByFlag(tokens, tokenLocalIdx, topology, PunctuationTokenFlags.IsInfinitive))
            return ParentheticalDecision.ForbidCommas;

        // Hard syntactic veto: "однак" / "проте" at sentence start is a coordinating conjunction (§ 158.I.11 прим. 1в)
        if (norm is "однак" or "проте" && IsFirstWordInSentence(tokens, tokenLocalIdx))
            return ParentheticalDecision.ForbidCommas;

        // Hard syntactic veto: "звичайно" immediately before finite verb/adjective with no preceding comma acts as adverb
        if (norm == "звичайно" && !HasPrecedingComma(tokens, tokenLocalIdx) &&
            IsFollowedByFlag(tokens, tokenLocalIdx, topology, PunctuationTokenFlags.IsFiniteVerb))
        {
            return ParentheticalDecision.ForbidCommas;
        }

        float score = 0f;

        if (norm is "однак" or "проте" && !IsFirstWordInSentence(tokens, tokenLocalIdx))
            score += 0.90f;

        if (!_ngramModel.IsEmpty)
        {
            Token? nextWord = FindNextWord(tokens, tokenLocalIdx + 1);
            if (nextWord is not null)
            {
                ulong hTarget = MurmurHash3.Hash(norm);
                ulong hNext = MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(nextWord.NormalizedText));
                byte bi = _ngramModel.GetBigramScore(hTarget, hNext);

                if (bi >= 120)
                    score -= 0.85f;
            }
        }

        if (score >= AbstentionThreshold)
            return ParentheticalDecision.RequireCommas;

        if (score <= -AbstentionThreshold)
            return ParentheticalDecision.ForbidCommas;

        return ParentheticalDecision.Abstain;
    }

    private static bool IsFollowedByFlag(
        IReadOnlyList<Token> tokens,
        int idx,
        IUkClauseTopologyLayer topology,
        PunctuationTokenFlags requiredFlag)
    {
        Token? next = FindNextWord(tokens, idx + 1);
        return next is not null && (topology.GetTokenFlags(next.DocumentIndex) & requiredFlag) != 0;
    }

    private static bool HasPrecedingComma(IReadOnlyList<Token> tokens, int idx)
    {
        for (int i = idx - 1; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            return tokens[i].Kind == TokenKind.Punctuation && tokens[i].Text == ",";
        }

        return false;
    }

    private static bool IsFirstWordInSentence(IReadOnlyList<Token> tokens, int idx)
    {
        for (int i = 0; i < idx; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
                return false;
        }

        return true;
    }

    private static Token? FindNextWord(IReadOnlyList<Token> tokens, int from)
    {
        for (int i = from; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == TokenKind.Word)
                return tokens[i];
        }

        return null;
    }
}
