using Pero.Core.Document;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;

namespace Pero.Languages.Uk_UA.Components.Segmentation.Rules;

public sealed class DirectSpeechBoundaryRule : ISentenceBoundaryRule
{
    private readonly IUkrainianSegmentationProfile _profile;

    public DirectSpeechBoundaryRule(IUkrainianSegmentationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    public SentenceBoundaryDecision Check(IReadOnlyList<Token> tokens, int currentIndex)
    {
        int i = currentIndex + 1;
        while (i < tokens.Count &&
               (_profile.ClosingQuotes.Contains(tokens[i].Text) || tokens[i].Kind == TokenKind.Whitespace))
        {
            i++;
        }

        if (i >= tokens.Count)
            return SentenceBoundaryDecision.Pass;

        Token token = tokens[i];
        if (token.Text is not ("—" or "–" or "-"))
            return SentenceBoundaryDecision.Pass;

        Token? nextAfterDash = tokens.GetNextSignificant(i);
        if (nextAfterDash is null)
            return SentenceBoundaryDecision.Pass;

        if (nextAfterDash.IsLowerCase())
            return SentenceBoundaryDecision.DoNotBreak;

        if (_profile.StructuralAbbreviations.Contains(nextAfterDash.Text.ToLower(UkrainianLexer.UkCulture)))
            return SentenceBoundaryDecision.DoNotBreak;

        return SentenceBoundaryDecision.Pass;
    }
}
