using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Morphosyntax;

public readonly record struct InflectedRepairCandidate(
    string Form,
    UkMorphologyTag Tag,
    byte QualityTier,
    int ContextNgramScore,
    int EditDistance,
    byte Frequency);

public readonly record struct RepairQuery(
    string OriginalWordNormalized,
    IReadOnlyList<MorphologicalEntry> OriginalEntries,
    AgreementConflict Conflict,
    ulong PrevWordHash,
    ulong NextWordHash,
    int MaxResults = 3);

/// <summary>
/// Stateless paradigm-driven grammatical repair synthesizer projecting a mis-inflected Ukrainian word's
/// lemma into the highest-ranked modern standard form satisfying a target <see cref="AgreementConflict"/>.
/// Ranks ties deterministically by quality tier, bidirectional N-gram support, minimal edit distance,
/// corpus unigram frequency, and ordinal form order.
/// </summary>
public sealed class InflectionalRepairEngine
{
    private const int MaxStackEditLength = 64;

    private readonly IMorphologicalLexicon<UkMorphologyTag> _lexicon;
    private readonly NgramLanguageModel _ngramModel;
    private readonly MorphologyAgreementProfile _profile;

    public InflectionalRepairEngine(
        IMorphologicalLexicon<UkMorphologyTag> lexicon,
        NgramLanguageModel ngramModel,
        MorphologyAgreementProfile profile)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(ngramModel);
        ArgumentNullException.ThrowIfNull(profile);

        _lexicon = lexicon;
        _ngramModel = ngramModel;
        _profile = profile;
    }

    public IReadOnlyList<InflectedRepairCandidate> GenerateRepairs(in RepairQuery query)
    {
        if (string.IsNullOrEmpty(query.OriginalWordNormalized) || query.OriginalEntries.Count == 0 || query.MaxResults <= 0)
            return [];

        if (query.Conflict.Relation == ConflictRelationKind.NumeralGenderAgreement)
            return GenerateGenderedNumeralRepairs(in query);

        GrammarAspect originalVerbAspect = ExtractOriginalVerbAspect(query.OriginalEntries);
        var seenLemmas = new HashSet<string>(StringComparer.Ordinal);
        var bestByForm = new Dictionary<string, InflectedRepairCandidate>(StringComparer.Ordinal);
        int maxAllowedEdits = query.Conflict.RequiresInfinitive
            ? Math.Max(5, _profile.RepairThresholds.MaxEditDistanceForRealWordRepair)
            : _profile.RepairThresholds.MaxEditDistanceForRealWordRepair;

        for (int e = 0; e < query.OriginalEntries.Count; e++)
        {
            MorphologicalEntry entry = query.OriginalEntries[e];
            if (entry.Tag is not UkMorphologyTag entryTag || entryTag.PartOfSpeech != query.Conflict.ExpectedPos)
                continue;

            if (!seenLemmas.Add(entry.Lemma))
                continue;

            IReadOnlyList<WordForm<UkMorphologyTag>> allForms = _lexicon.GetAllForms(entry.Lemma);
            for (int f = 0; f < allForms.Count; f++)
            {
                WordForm<UkMorphologyTag> wf = allForms[f];
                if (string.Equals(wf.Form, query.OriginalWordNormalized, StringComparison.Ordinal))
                    continue;

                PackedUkTag packed = MorphBitmaskCodec.Pack(wf.Tag);
                if (packed.IsBadOrVulgar || packed.IsNonStandard)
                    continue;

                if (!SatisfiesConflictConstraint(packed, wf.Form.AsSpan(), wf.Tag, query.Conflict, originalVerbAspect))
                    continue;

                int editDist = ComputeUnweightedDamerauLevenshtein(query.OriginalWordNormalized.AsSpan(), wf.Form.AsSpan());
                if (editDist > maxAllowedEdits)
                    continue;

                byte freq = _lexicon.TryGetFrequencyAndTags(wf.Form.AsSpan(), out byte actualFreq, out _)
                    ? actualFreq
                    : (byte)0;

                int ngramScore = ComputeContextNgramScore(wf.Form, query.PrevWordHash, query.NextWordHash);
                byte qualityTier = MorphBitmaskCodec.ComputeQualityTier(packed);

                var candidate = new InflectedRepairCandidate(wf.Form, wf.Tag, qualityTier, ngramScore, editDist, freq);
                if (!bestByForm.TryGetValue(wf.Form, out InflectedRepairCandidate existing) ||
                    CompareCandidates(candidate, existing) < 0)
                {
                    bestByForm[wf.Form] = candidate;
                }
            }
        }

        if (bestByForm.Count == 0)
            return [];

        var sorted = new List<InflectedRepairCandidate>(bestByForm.Values);
        sorted.Sort(CompareCandidates);
        return sorted.Count <= query.MaxResults ? sorted : sorted.GetRange(0, query.MaxResults);
    }

    private IReadOnlyList<InflectedRepairCandidate> GenerateGenderedNumeralRepairs(in RepairQuery query)
    {
        if (!_profile.GenderedNumeralLookup.TryGetValue(query.OriginalWordNormalized, out GenderedNumeralGroup? group))
            return [];

        GrammarGender? targetGender = MorphBitmaskCodec.ToSingleGender(query.Conflict.ExpectedGenders);
        if (!targetGender.HasValue)
            return [];

        string replacement = group.ResolveForGender(targetGender.Value);
        if (string.Equals(replacement, query.OriginalWordNormalized, StringComparison.Ordinal))
            return [];

        if (!_lexicon.TryGetFrequencyAndTags(replacement.AsSpan(), out byte freq, out UkMorphologyTag[] tags))
            return [];

        UkMorphologyTag selectedTag = tags.Length > 0
            ? tags[0]
            : new UkMorphologyTag(PartOfSpeech.Numeral, GrammarCase.Nominative, targetGender.Value);

        int ngramScore = ComputeContextNgramScore(replacement, query.PrevWordHash, query.NextWordHash);
        int editDist = ComputeUnweightedDamerauLevenshtein(query.OriginalWordNormalized.AsSpan(), replacement.AsSpan());
        return [new InflectedRepairCandidate(replacement, selectedTag, QualityTier: 0, ngramScore, editDist, freq)];
    }

    private static bool SatisfiesConflictConstraint(
        PackedUkTag packed,
        ReadOnlySpan<char> formSpan,
        UkMorphologyTag rawTag,
        AgreementConflict conflict,
        GrammarAspect originalVerbAspect)
    {
        if (packed.Pos != conflict.ExpectedPos)
            return false;

        if (conflict.RequiresInfinitive)
        {
            if (!packed.IsInfinitive || !MorphBitmaskCodec.IsStandardInfinitiveForm(formSpan))
                return false;

            return originalVerbAspect == GrammarAspect.None ||
                   rawTag.Aspect == GrammarAspect.None ||
                   rawTag.Aspect == originalVerbAspect;
        }

        if (conflict.ExpectedCases != CaseMask.None &&
            !packed.IsUninflected &&
            (packed.Cases & conflict.ExpectedCases) == CaseMask.None)
        {
            return false;
        }

        if (conflict.ExpectedNumbers != NumberMask.None &&
            !packed.IsUninflected &&
            packed.Number != NumberMask.None &&
            (packed.Number & conflict.ExpectedNumbers) == NumberMask.None)
        {
            return false;
        }

        bool isPluralTarget = conflict.ExpectedNumbers == NumberMask.Plural;
        if (!isPluralTarget &&
            conflict.ExpectedGenders != GenderMask.None &&
            packed.Gender != GenderMask.None &&
            (packed.Gender & conflict.ExpectedGenders) == GenderMask.None)
        {
            return false;
        }

        if (conflict.ExpectedAnimacy != AnimacyMask.None &&
            (conflict.ExpectedCases & CaseMask.Accusative) != CaseMask.None &&
            !MorphBitmaskCodec.AnimacyMatches(packed.Animacy, conflict.ExpectedAnimacy))
        {
            // Enforce animacy strictly when the candidate only matches in Accusative
            CaseMask sharedCases = packed.Cases & conflict.ExpectedCases;
            if (sharedCases == CaseMask.Accusative)
                return false;
        }

        if (conflict.ExpectedTenses != TenseMask.None &&
            (packed.Tense == TenseMask.None || (packed.Tense & conflict.ExpectedTenses) == TenseMask.None))
        {
            return false;
        }

        if (conflict.ExpectedPersons != PersonMask.None &&
            (packed.Person == PersonMask.None || (packed.Person & conflict.ExpectedPersons) == PersonMask.None))
        {
            return false;
        }

        if (conflict.ExpectedPos == PartOfSpeech.Verb &&
            originalVerbAspect != GrammarAspect.None &&
            rawTag.Aspect != GrammarAspect.None &&
            rawTag.Aspect != originalVerbAspect)
        {
            return false;
        }

        return true;
    }

    private int ComputeContextNgramScore(string candidateForm, ulong prevWordHash, ulong nextWordHash)
    {
        if (_ngramModel.IsEmpty)
            return 0;

        ulong formHash = MurmurHash3.Hash(candidateForm);
        int score = 0;

        if (prevWordHash != 0UL)
            score += _ngramModel.GetBigramScore(prevWordHash, formHash);

        if (nextWordHash != 0UL)
            score += _ngramModel.GetBigramScore(formHash, nextWordHash);

        if (prevWordHash != 0UL && nextWordHash != 0UL)
            score += 2 * _ngramModel.GetTrigramScore(prevWordHash, formHash, nextWordHash);

        return score;
    }

    private static GrammarAspect ExtractOriginalVerbAspect(IReadOnlyList<MorphologicalEntry> entries)
    {
        GrammarAspect aspect = GrammarAspect.None;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is UkMorphologyTag { PartOfSpeech: PartOfSpeech.Verb } vt && vt.Aspect != GrammarAspect.None)
            {
                if (aspect == GrammarAspect.None)
                    aspect = vt.Aspect;
                else if (aspect != vt.Aspect)
                    return GrammarAspect.None;
            }
        }

        return aspect;
    }

    private static int CompareCandidates(InflectedRepairCandidate left, InflectedRepairCandidate right)
    {
        int tierCmp = left.QualityTier.CompareTo(right.QualityTier);
        if (tierCmp != 0)
            return tierCmp;

        int ngramCmp = right.ContextNgramScore.CompareTo(left.ContextNgramScore);
        if (ngramCmp != 0)
            return ngramCmp;

        int editCmp = left.EditDistance.CompareTo(right.EditDistance);
        if (editCmp != 0)
            return editCmp;

        int freqCmp = right.Frequency.CompareTo(left.Frequency);
        if (freqCmp != 0)
            return freqCmp;

        return string.CompareOrdinal(left.Form, right.Form);
    }

    internal static int ComputeUnweightedDamerauLevenshtein(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int n = a.Length;
        int m = b.Length;
        if (n == 0)
            return m;
        if (m == 0)
            return n;

        if (n > MaxStackEditLength || m > MaxStackEditLength)
            return Math.Abs(n - m) + 4;

        int stride = m + 1;
        Span<int> prevPrev = stackalloc int[stride];
        Span<int> prev = stackalloc int[stride];
        Span<int> curr = stackalloc int[stride];

        for (int j = 0; j <= m; j++)
            prev[j] = j;

        for (int i = 1; i <= n; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int del = prev[j] + 1;
                int ins = curr[j - 1] + 1;
                int sub = prev[j - 1] + cost;

                int min = del < ins ? del : ins;
                if (sub < min)
                    min = sub;

                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    int transp = prevPrev[j - 2] + 1;
                    if (transp < min)
                        min = transp;
                }

                curr[j] = min;
            }

            curr.CopyTo(prevPrev);
            Span<int> tmp = prevPrev;
            prevPrev = prev;
            prev = curr;
            curr = tmp;
        }

        return prev[m];
    }
}
