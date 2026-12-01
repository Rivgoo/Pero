using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;

namespace Pero.Engine.Spelling.RealWord;

public readonly struct RealWordRuleInput<TTag>(
    Sentence sentence,
    Token targetToken,
    Token? previousSignificant,
    Token? nextSignificant,
    IMorphologyLayer morphologyLayer,
    IMorphologicalLexicon<TTag> lexicon,
    NgramLanguageModel ngramModel)
    where TTag : MorphologicalTag
{
    public Sentence Sentence { get; } = sentence;
    public Token TargetToken { get; } = targetToken;
    public Token? PreviousSignificant { get; } = previousSignificant;
    public Token? NextSignificant { get; } = nextSignificant;
    public IMorphologyLayer MorphologyLayer { get; } = morphologyLayer;
    public IMorphologicalLexicon<TTag> Lexicon { get; } = lexicon;
    public NgramLanguageModel NgramModel { get; } = ngramModel;
}

/// <summary>
/// High-precision language-specific syntactic impossibility rule proposing corrections
/// for valid-in-lexicon real-word typographical errors (Gate A).
/// </summary>
public interface IRealWordSyntacticRule<TTag> where TTag : MorphologicalTag
{
    void Evaluate(in RealWordRuleInput<TTag> input, ICollection<CorrectionCandidate<TTag>> destination);
}
