using Pero.Core.Document;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;

namespace Pero.Languages.Uk_UA.Components.Segmentation.Rules;

/// <summary>
/// Ukrainian sentence boundary disambiguator preventing erroneous breaks after initials,
/// composite abbreviations (e.g., "і т. д.", "с.-г."), titles, measurement units, and embedded parentheticals.
/// </summary>
public sealed class AbbreviationBoundaryRule : ISentenceBoundaryRule
{
    private readonly IUkrainianSegmentationProfile _profile;

    public AbbreviationBoundaryRule(IUkrainianSegmentationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    public SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex)
    {
        if (tokens[currentIndex].Text != ".")
            return SentenceBoundaryDecision.Pass;

        var (prev, prevIndex) = tokens.GetPreviousSignificantWithIndex(currentIndex);
        var (effectivePrev, effectivePrevIndex) = ResolveEffectivePreviousToken(tokens, prev, prevIndex);
        Token? next = tokens.GetNextSignificant(currentIndex);

        if (effectivePrev is null)
            return SentenceBoundaryDecision.Break;

        Token? nextAfterClosing = tokens.GetNextSignificantSkippingClosing(currentIndex, _profile.ClosingQuotes);
        if (nextAfterClosing.IsLowerCase())
            return SentenceBoundaryDecision.DoNotBreak;

        string textLower = effectivePrev.Text.ToLower(UkrainianLexer.UkCulture);
        if (IsCompositeAbbreviation(tokens, effectivePrevIndex, textLower))
            return next.IsCapitalized() ? SentenceBoundaryDecision.Break : SentenceBoundaryDecision.DoNotBreak;

        return EvaluateAbbreviationCategory(tokens, currentIndex, prev, effectivePrev, effectivePrevIndex, textLower, next);
    }

    private SentenceBoundaryDecision EvaluateAbbreviationCategory(
        IReadOnlyList<Token> tokens,
        int dotIndex,
        Token? immediatePrev,
        Token effectivePrev,
        int effectivePrevIndex,
        string textLower,
        Token? next)
    {
        var (wordBefore, _) = tokens.GetPreviousSignificantWithIndex(effectivePrevIndex);
        bool hasNumberOrSymbolBefore = IsNumberOrUnitPrefix(wordBefore);

        bool isInitial = effectivePrev.IsInitial() && !hasNumberOrSymbolBefore;
        bool isStructural = _profile.StructuralAbbreviations.Contains(textLower);
        bool isTitle = _profile.TitleAbbreviations.Contains(textLower);
        bool isUnit = _profile.UnitAbbreviations.Contains(textLower) || (effectivePrev.IsInitial() && hasNumberOrSymbolBefore);

        if (isStructural && hasNumberOrSymbolBefore)
        {
            isStructural = false;
            isUnit = true;
        }
        else if (isStructural && isUnit)
        {
            isUnit = false;
        }

        if (isInitial)
            return EvaluateInitialBoundary(tokens, dotIndex, effectivePrevIndex, next);

        if (isStructural || isTitle)
        {
            SentenceBoundaryDecision structuralDecision = EvaluateStructuralOrTitleBoundary(tokens, dotIndex, next);
            if (structuralDecision != SentenceBoundaryDecision.Pass)
                return structuralDecision;
        }

        if (isUnit)
        {
            SentenceBoundaryDecision unitDecision = EvaluateUnitBoundary(tokens, effectivePrevIndex, next);
            if (unitDecision != SentenceBoundaryDecision.Pass)
                return unitDecision;
        }

        if (immediatePrev.IsNumber())
        {
            if (next.IsNumber())
                return SentenceBoundaryDecision.DoNotBreak;
            if (next.IsCapitalized())
                return SentenceBoundaryDecision.Break;
        }

        return SentenceBoundaryDecision.Pass;
    }

    private SentenceBoundaryDecision EvaluateInitialBoundary(
        IReadOnlyList<Token> tokens,
        int dotIndex,
        int effectivePrevIndex,
        Token? next)
    {
        if (next.IsInitial())
            return SentenceBoundaryDecision.DoNotBreak;

        if (!next.IsCapitalized())
            return SentenceBoundaryDecision.Pass;

        Token? actualNext = dotIndex + 1 < tokens.Count ? tokens[dotIndex + 1] : null;
        if (actualNext?.Kind != TokenKind.Whitespace)
            return SentenceBoundaryDecision.DoNotBreak;

        return IsEndOfSentenceInitials(tokens, effectivePrevIndex)
            ? SentenceBoundaryDecision.Break
            : SentenceBoundaryDecision.DoNotBreak;
    }

    private SentenceBoundaryDecision EvaluateStructuralOrTitleBoundary(
        IReadOnlyList<Token> tokens,
        int dotIndex,
        Token? next)
    {
        Token? realNext = tokens.GetNextSignificantSkippingClosing(dotIndex, _profile.ClosingQuotes);

        if (realNext.IsInternalPunctuation() || realNext.IsLowerCase())
            return SentenceBoundaryDecision.DoNotBreak;

        if (next.IsCapitalized() || next.IsNumber())
            return SentenceBoundaryDecision.DoNotBreak;

        return SentenceBoundaryDecision.Pass;
    }

    private SentenceBoundaryDecision EvaluateUnitBoundary(
        IReadOnlyList<Token> tokens,
        int effectivePrevIndex,
        Token? next)
    {
        if (IsDateSentenceStarter(tokens, effectivePrevIndex))
            return SentenceBoundaryDecision.DoNotBreak;

        if (next.IsCapitalized())
            return SentenceBoundaryDecision.Break;

        if (next.IsNumber())
            return SentenceBoundaryDecision.DoNotBreak;

        return SentenceBoundaryDecision.Pass;
    }

    private (Token? Token, int Index) ResolveEffectivePreviousToken(
        IReadOnlyList<Token> tokens,
        Token? prev,
        int prevIndex)
    {
        if (prev is not null && _profile.ClosingQuotes.Contains(prev.Text))
            return tokens.GetPreviousSignificantWithIndex(prevIndex);

        return (prev, prevIndex);
    }

    private bool IsCompositeAbbreviation(IReadOnlyList<Token> tokens, int lastPartIndex, string lastPartText)
    {
        var (prevSep, sepIndex) = tokens.GetPreviousSignificantWithIndex(lastPartIndex);
        if (prevSep is null)
            return false;

        if (prevSep.Text == "-")
        {
            var (prevDot, dotIndex) = tokens.GetPreviousSignificantWithIndex(sepIndex);
            if (prevDot?.Text != ".")
                return false;

            var (firstPart, _) = tokens.GetPreviousSignificantWithIndex(dotIndex);
            if (firstPart is { Kind: TokenKind.Word })
            {
                string hyphenCompositeKey = $"{firstPart.Text.ToLower(UkrainianLexer.UkCulture)}.-{lastPartText}";
                return _profile.StructuralAbbreviations.Contains(hyphenCompositeKey);
            }

            return false;
        }

        if (prevSep.Text == ".")
        {
            var (firstPart, _) = tokens.GetPreviousSignificantWithIndex(sepIndex);
            if (firstPart is { Kind: TokenKind.Word })
            {
                string compositeKey = $"{firstPart.Text.ToLower(UkrainianLexer.UkCulture)}.{lastPartText}";
                return _profile.StructuralAbbreviations.Contains(compositeKey);
            }
        }

        return false;
    }

    private bool IsEndOfSentenceInitials(IReadOnlyList<Token> tokens, int lastInitialIndex)
    {
        var (prevDot, pdIndex) = tokens.GetPreviousSignificantWithIndex(lastInitialIndex);
        if (prevDot?.Text != ".")
            return false;

        var (firstInitial, fiIndex) = tokens.GetPreviousSignificantWithIndex(pdIndex);
        if (!firstInitial.IsInitial())
            return false;

        var (surname, sIndex) = tokens.GetPreviousSignificantWithIndex(fiIndex);
        if (!surname.IsCapitalized() || surname.IsInitial())
            return false;

        var (beforeSurname, _) = tokens.GetPreviousSignificantWithIndex(sIndex);
        bool isFirstWord = beforeSurname is null ||
                           (beforeSurname.Kind == TokenKind.Punctuation && _profile.Terminators.Contains(beforeSurname.Text));

        return !isFirstWord;
    }

    private bool IsDateSentenceStarter(IReadOnlyList<Token> tokens, int abbrIndex)
    {
        var (valToken, valIndex) = tokens.GetPreviousSignificantWithIndex(abbrIndex);
        if (valToken is null || (valToken.Kind != TokenKind.Number && !valToken.IsCapitalized()))
            return false;

        var (prepToken, prepIndex) = tokens.GetPreviousSignificantWithIndex(valIndex);
        if (prepToken is null || prepToken.Kind != TokenKind.Word || !prepToken.IsCapitalized())
            return false;

        var (beforePrep, _) = tokens.GetPreviousSignificantWithIndex(prepIndex);
        return beforePrep is null ||
               (beforePrep.Kind == TokenKind.Punctuation && _profile.Terminators.Contains(beforePrep.Text));
    }

    private static bool IsNumberOrUnitPrefix(Token? wordBefore) =>
        wordBefore.IsNumber() ||
        (wordBefore is not null &&
         (wordBefore.Kind == TokenKind.Symbol || wordBefore.Text is "/" or "-" or "°"));
}
