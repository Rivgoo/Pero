using System.Collections.Frozen;
using Pero.Core.Document;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.RealWord;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling.Context;

/// <summary>
/// High-precision Gate-A Ukrainian closed-class syntactic impossibility detector (RW-01..RW-07)
/// recovering valid-in-lexicon real-word errors (TYP-I02, I03, I06, I08, I17, I19, K08, K09).
/// Consumes externalized pronoun and relative-adjective tables from <see cref="MorphologyAgreementProfile"/>
/// when supplied, and serves as a fallback for RW-05/RW-06 if Grammar rules are disabled.
/// </summary>
public sealed class UkRealWordSyntacticRule : IRealWordSyntacticRule<UkMorphologyTag>
{
    private const GrammarFeatures NonStandardSecondaryVerbFeatures =
        GrammarFeatures.Colloquial | GrammarFeatures.Archaic | GrammarFeatures.Rare |
        GrammarFeatures.Substandard | GrammarFeatures.Bad;

    private static readonly FrozenSet<string> _strictGenitivePrepositions =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "без", "для", "біля", "після", "проти", "серед", "навколо", "щодо"
        }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> _fallbackPronounForms =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "я", "мене", "мені", "мною",
            "ти", "тебе", "тобі", "тобою",
            "він", "його", "йому", "ним", "нього", "ньому", "нім",
            "вона", "її", "їй", "нею", "неї", "ній",
            "воно",
            "ми", "нас", "нам", "нами",
            "ви", "вас", "вам", "вами",
            "вони", "їх", "їм", "ними", "них",
            "себе", "собі", "собою",
            "хто", "кого", "кому", "ким", "що", "чого", "чому", "чим",
            "ніхто", "ніщо", "нікого", "нічого", "дехто", "дещо", "хтось", "щось",
            "це", "те", "все", "усе", "цього", "цьому", "цим", "того", "тому", "тим"
        }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> _fallbackRelativePronominalAdjLemmas =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "який", "котрий", "чий", "такий", "цей", "той", "весь", "увесь", "сам", "інший"
        }.ToFrozenSet(StringComparer.Ordinal);

    private readonly RealWordRulesProfile _rulesProfile;
    private readonly ArtifactsProfile _artifactsProfile;
    private readonly FrozenSet<string> _pronounForms;
    private readonly FrozenSet<string> _relativePronominalAdjLemmas;

    public UkRealWordSyntacticRule(
        RealWordRulesProfile rulesProfile,
        ArtifactsProfile artifactsProfile,
        MorphologyAgreementProfile? agreementProfile = null)
    {
        ArgumentNullException.ThrowIfNull(rulesProfile);
        ArgumentNullException.ThrowIfNull(artifactsProfile);

        _rulesProfile = rulesProfile;
        _artifactsProfile = artifactsProfile;
        _pronounForms = agreementProfile is { PronounForms.Count: > 0 }
            ? agreementProfile.PronounForms
            : _fallbackPronounForms;
        _relativePronominalAdjLemmas = agreementProfile is { RelativePronominalAdjLemmas.Count: > 0 }
            ? agreementProfile.RelativePronominalAdjLemmas
            : _fallbackRelativePronominalAdjLemmas;
    }

    public void Evaluate(in RealWordRuleInput<UkMorphologyTag> input, ICollection<CorrectionCandidate<UkMorphologyTag>> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        string word = UkrainianWordNormalizer.NormalizeForLexicon(input.TargetToken.NormalizedText);

        // RW-07: Russian mobile autocorrect override strictly inside known Ukrainian-dominant prose (TYP-K09)
        if (_rulesProfile.RussianAutocorrectOverrides.TryGetValue(word, out string? ukReplacement) &&
            IsUkrainianDominantSentence(in input))
        {
            EmitCandidate(ukReplacement, 0.20f, 0.95f, "RealWord.RuOverride", input.Lexicon, destination);
            return;
        }

        // RW-01: "на" + unambiguously finite non-imperative Verb -> "не" (TYP-I06)
        if (string.Equals(word, "на", StringComparison.Ordinal) &&
            input.NextSignificant is { Kind: TokenKind.Word } nextForNa &&
            IsStrictlyFiniteVerb(input.MorphologyLayer.GetCandidates(nextForNa.DocumentIndex)))
        {
            if (HasNgramSupport(in input, "не", nextForNa.NormalizedText))
            {
                EmitCandidate("не", 0.25f, 0.95f, "RealWord.NaToNe", input.Lexicon, destination);
                return;
            }
        }

        // RW-02: "де" + strictly Genitive Noun -> "до" (TYP-I08)
        if (string.Equals(word, "де", StringComparison.Ordinal) &&
            input.NextSignificant is { Kind: TokenKind.Word } nextForDe &&
            IsStrictlyCaseNoun(input.MorphologyLayer.GetCandidates(nextForDe.DocumentIndex), GrammarCase.Genitive))
        {
            if (HasNgramSupport(in input, "до", nextForDe.NormalizedText))
            {
                EmitCandidate("до", 0.25f, 0.94f, "RealWord.DeToDo", input.Lexicon, destination);
                return;
            }
        }

        // RW-03: "море" + strictly Infinitive Verb -> "може" (TYP-I17)
        if (string.Equals(word, "море", StringComparison.Ordinal) &&
            input.NextSignificant is { Kind: TokenKind.Word } nextForMore &&
            IsStrictlyInfinitiveVerb(input.MorphologyLayer.GetCandidates(nextForMore.DocumentIndex)))
        {
            EmitCandidate("може", 0.25f, 0.95f, "RealWord.MoreToMozhe", input.Lexicon, destination);
            return;
        }

        // RW-04: Finite Verb + "мине" -> "мене" (TYP-I19)
        if (string.Equals(word, "мине", StringComparison.Ordinal) &&
            input.PreviousSignificant is { Kind: TokenKind.Word } prevForMyne &&
            IsVerbWithFiniteForm(input.MorphologyLayer.GetCandidates(prevForMyne.DocumentIndex)))
        {
            ulong prevHash = MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(prevForMyne.NormalizedText));
            ulong myneHash = MurmurHash3.Hash(word);
            byte badPairBi = input.NgramModel.IsEmpty ? (byte)0 : input.NgramModel.GetBigramScore(prevHash, myneHash);
            string nextWord = input.NextSignificant is { Kind: TokenKind.Word } nxt
                ? UkrainianWordNormalizer.NormalizeForLexicon(nxt.NormalizedText)
                : string.Empty;

            if (badPairBi == 0 && (input.NgramModel.IsEmpty || HasNgramSupport(in input, "мене", nextWord)))
            {
                EmitCandidate("мене", 0.20f, 0.94f, "RealWord.MyneToMene", input.Lexicon, destination);
                return;
            }
        }

        // RW-05: Strict Genitive Preposition + non-Genitive Noun fallback (superseded by UK_UA_GRAMMAR_PREPOSITION_CASE when Grammar is enabled)
        if (input.PreviousSignificant is { Kind: TokenKind.Word } prevPrep &&
            _strictGenitivePrepositions.Contains(prevPrep.NormalizedText))
        {
            if (TryFixPrepositionCaseViolation(in input, prevPrep, word, destination))
                return;
        }

        // RW-06: Strictly Adjective + strictly Noun fallback (superseded by UK_UA_GRAMMAR_ADJ_NOUN_AGREEMENT when Grammar is enabled)
        if (input.NextSignificant is { Kind: TokenKind.Word } nextNoun)
            TryFixAdjectiveNounAgreement(in input, word, nextNoun, destination);
    }

    private static bool TryFixPrepositionCaseViolation(
        in RealWordRuleInput<UkMorphologyTag> input,
        Token prevPrep,
        string word,
        ICollection<CorrectionCandidate<UkMorphologyTag>> destination)
    {
        IReadOnlyList<MorphologicalEntry> entries = input.MorphologyLayer.GetCandidates(input.TargetToken.DocumentIndex);
        if (entries.Count == 0 || !AllMatchPos(entries, PartOfSpeech.Noun))
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag { Case: GrammarCase.Genitive or GrammarCase.Uninflected or GrammarCase.None })
                return false;
        }

        string lemma = entries[0].Lemma;
        IReadOnlyList<WordForm<UkMorphologyTag>> forms = input.Lexicon.GetAllForms(lemma);
        ulong prepHash = MurmurHash3.Hash(prevPrep.NormalizedText);

        for (int i = 0; i < forms.Count; i++)
        {
            WordForm<UkMorphologyTag> form = forms[i];
            if (form.Tag.PartOfSpeech != PartOfSpeech.Noun || form.Tag.Case != GrammarCase.Genitive)
                continue;

            if (!IsWithinEditDistanceTwo(word.AsSpan(), form.Form.AsSpan()))
                continue;

            if (!input.NgramModel.IsEmpty && input.NgramModel.GetBigramScore(prepHash, MurmurHash3.Hash(form.Form)) == 0)
                continue;

            EmitCandidate(form.Form, 0.30f, 0.92f, "RealWord.PrepCase", input.Lexicon, destination);
            return true;
        }

        return false;
    }

    private void TryFixAdjectiveNounAgreement(
        in RealWordRuleInput<UkMorphologyTag> input,
        string word,
        Token nextNoun,
        ICollection<CorrectionCandidate<UkMorphologyTag>> destination)
    {
        string nextNounNorm = UkrainianWordNormalizer.NormalizeForLexicon(nextNoun.NormalizedText);
        if (_pronounForms.Contains(nextNounNorm))
            return;

        IReadOnlyList<MorphologicalEntry> adjEntries = input.MorphologyLayer.GetCandidates(input.TargetToken.DocumentIndex);
        IReadOnlyList<MorphologicalEntry> nounEntries = input.MorphologyLayer.GetCandidates(nextNoun.DocumentIndex);

        if (adjEntries.Count == 0 || nounEntries.Count == 0 ||
            !AllMatchPos(adjEntries, PartOfSpeech.Adjective) ||
            !AllMatchPos(nounEntries, PartOfSpeech.Noun))
        {
            return;
        }

        if (_relativePronominalAdjLemmas.Contains(adjEntries[0].Lemma))
            return;

        for (int a = 0; a < adjEntries.Count; a++)
        {
            if (adjEntries[a].Tag is not UkMorphologyTag adjTag)
                continue;

            for (int n = 0; n < nounEntries.Count; n++)
            {
                if (nounEntries[n].Tag is UkMorphologyTag nounTag && TagsAgree(adjTag, nounTag))
                    return;
            }
        }

        ulong nounHash = MurmurHash3.Hash(nextNounNorm);
        if (!input.NgramModel.IsEmpty && input.NgramModel.GetBigramScore(MurmurHash3.Hash(word), nounHash) > 0)
            return;

        string lemma = adjEntries[0].Lemma;
        IReadOnlyList<WordForm<UkMorphologyTag>> forms = input.Lexicon.GetAllForms(lemma);

        string? bestForm = null;
        byte bestBi = 0;

        for (int i = 0; i < forms.Count; i++)
        {
            WordForm<UkMorphologyTag> form = forms[i];
            if (form.Tag.PartOfSpeech != PartOfSpeech.Adjective)
                continue;

            bool agrees = false;
            for (int n = 0; n < nounEntries.Count; n++)
            {
                if (nounEntries[n].Tag is UkMorphologyTag nounTag && TagsAgree(form.Tag, nounTag))
                {
                    agrees = true;
                    break;
                }
            }

            if (!agrees || !IsWithinEditDistanceTwo(word.AsSpan(), form.Form.AsSpan()))
                continue;

            byte bi = input.NgramModel.IsEmpty
                ? (byte)50
                : input.NgramModel.GetBigramScore(MurmurHash3.Hash(form.Form), nounHash);

            if (bi >= 35 && bi > bestBi)
            {
                bestBi = bi;
                bestForm = form.Form;
            }
        }

        if (bestForm is not null)
            EmitCandidate(bestForm, 0.30f, 0.90f, "RealWord.AdjNounAgree", input.Lexicon, destination);
    }

    private bool IsUkrainianDominantSentence(in RealWordRuleInput<UkMorphologyTag> input)
    {
        int ruCount = 0;
        int knownUkCount = 0;
        int oovCount = 0;

        IReadOnlyList<Token> tokens = input.Sentence.Tokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word || tok.DocumentIndex == input.TargetToken.DocumentIndex)
                continue;

            if (tok.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic) ||
                _artifactsProfile.RuSentenceGuardWords.Contains(tok.NormalizedText) ||
                _rulesProfile.RussianAutocorrectOverrides.ContainsKey(tok.NormalizedText))
            {
                ruCount++;
                continue;
            }

            if (!tok.HasTrait(TokenTraits.ContainsCyrillic))
                continue;

            if (input.MorphologyLayer.IsKnownWord(tok.DocumentIndex))
                knownUkCount++;
            else
                oovCount++;
        }

        return ruCount == 0 && knownUkCount >= 2 && knownUkCount > oovCount;
    }

    private static bool HasNgramSupport(in RealWordRuleInput<UkMorphologyTag> input, string proposedWord, string nextWord)
    {
        if (input.NgramModel.IsEmpty)
            return true;

        ulong proposedHash = MurmurHash3.Hash(proposedWord);
        ulong nextHash = string.IsNullOrEmpty(nextWord) ? 0UL : MurmurHash3.Hash(nextWord);

        if (nextHash != 0UL && input.NgramModel.GetBigramScore(proposedHash, nextHash) > 0)
            return true;

        if (input.PreviousSignificant is { Kind: TokenKind.Word } prev)
        {
            ulong prevHash = MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(prev.NormalizedText));
            if (nextHash != 0UL && input.NgramModel.GetTrigramScore(prevHash, proposedHash, nextHash) > 0)
                return true;

            if (input.NgramModel.GetBigramScore(prevHash, proposedHash) > 0)
                return true;
        }

        return false;
    }

    private static void EmitCandidate(
        string word,
        float editCost,
        float confidence,
        string source,
        IMorphologicalLexicon<UkMorphologyTag> lexicon,
        ICollection<CorrectionCandidate<UkMorphologyTag>> destination)
    {
        if (word.Contains(' '))
        {
            destination.Add(new CorrectionCandidate<UkMorphologyTag>(
                word, editCost, 20, editCost - 0.50f, [], confidence, source));
            return;
        }

        if (!lexicon.TryGetFrequencyAndTags(word.AsSpan(), out byte freq, out UkMorphologyTag[] tags))
            return;

        float baseScore = editCost - (freq * 0.025f) - (confidence * 0.45f);
        destination.Add(new CorrectionCandidate<UkMorphologyTag>(
            word, editCost, freq, baseScore, tags, confidence, source));
    }

    private static bool AllMatchPos(IReadOnlyList<MorphologicalEntry> entries, PartOfSpeech pos)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag || tag.PartOfSpeech != pos)
                return false;
        }

        return entries.Count > 0;
    }

    private static bool IsVerbWithFiniteForm(IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        bool hasFiniteVerb = false;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag)
                return false;

            if (tag.PartOfSpeech == PartOfSpeech.Verb)
            {
                if (tag.Tense != GrammarTense.None)
                    hasFiniteVerb = true;

                continue;
            }

            if (tag.PartOfSpeech is PartOfSpeech.Adverb or PartOfSpeech.Conjunction or PartOfSpeech.Particle or PartOfSpeech.Preposition)
                return false;
        }

        return hasFiniteVerb;
    }

    private static bool IsStrictlyFiniteVerb(IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        bool hasStandardFinite = false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag tag)
                return false;

            bool isSecondaryVariant = (tag.Features & NonStandardSecondaryVerbFeatures) != 0;

            if (tag.PartOfSpeech != PartOfSpeech.Verb)
            {
                if (!isSecondaryVariant)
                    return false;

                continue;
            }

            if (tag.Tense == GrammarTense.None)
            {
                if (!isSecondaryVariant)
                    return false;
            }
            else
            {
                hasStandardFinite = true;
            }
        }

        return hasStandardFinite;
    }

    private static bool IsStrictlyInfinitiveVerb(IReadOnlyList<MorphologicalEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag { PartOfSpeech: PartOfSpeech.Verb } tag)
                return false;

            if (tag.Tense != GrammarTense.None || tag.Person != GrammarPerson.None || tag.Gender != GrammarGender.None)
                return false;
        }

        return true;
    }

    private static bool IsStrictlyCaseNoun(IReadOnlyList<MorphologicalEntry> entries, GrammarCase requiredCase)
    {
        if (entries.Count == 0)
            return false;

        bool hasRequired = false;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag { PartOfSpeech: PartOfSpeech.Noun } tag)
                return false;

            if (tag.Case is GrammarCase.Nominative or GrammarCase.Accusative or GrammarCase.Locative)
                return false;

            if (tag.Case == requiredCase)
                hasRequired = true;
        }

        return hasRequired;
    }

    private static bool TagsAgree(UkMorphologyTag adj, UkMorphologyTag noun)
    {
        if (noun.Case != GrammarCase.None && adj.Case != GrammarCase.None && noun.Case != adj.Case)
            return false;

        if (noun.Number != GrammarNumber.None && adj.Number != GrammarNumber.None && noun.Number != adj.Number)
            return false;

        if (noun.Number != GrammarNumber.Plural &&
            noun.Gender != GrammarGender.None &&
            adj.Gender != GrammarGender.None &&
            noun.Gender != adj.Gender)
        {
            return false;
        }

        return true;
    }

    private static bool IsWithinEditDistanceTwo(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (Math.Abs(a.Length - b.Length) > 2)
            return false;

        int commonPrefix = 0;
        int minLen = Math.Min(a.Length, b.Length);
        while (commonPrefix < minLen && a[commonPrefix] == b[commonPrefix])
            commonPrefix++;

        int remA = a.Length - commonPrefix;
        int remB = b.Length - commonPrefix;
        return Math.Max(remA, remB) <= 2;
    }
}
