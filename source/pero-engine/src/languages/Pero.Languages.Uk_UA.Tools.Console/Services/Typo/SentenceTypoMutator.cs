using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Models;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo;

/// <summary>
/// Generates realistic multi-token, boundary, spacing, punctuation, HTML entity, real-word,
/// compound-hyphen, gibberish-abstention, and stress-mark negative-immunity benchmark cases directly
/// from clean Ukrainian sentences.
/// </summary>
public sealed class SentenceTypoMutator(IMorphologicalLexicon<UkMorphologyTag> lexicon)
{
    public const int MutatorCount = 14;

    private static readonly char[] _bottomRowSpaceChars = ['с', 'м', 'и', 'т', 'ь', 'б'];
    private static readonly string[] _gibberishSamples = ["аівпаівп", "фівапролд", "йцукенгшщ", "ячсмитьбю"];

    private readonly IMorphologicalLexicon<UkMorphologyTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));

    public GeneratedTypoBenchmarkCase? TryMutateSentence(
        string cleanSentence,
        IReadOnlyList<(int Start, int Length)> wordSpans,
        int mutationSlot,
        Random random,
        string caseId)
    {
        ArgumentNullException.ThrowIfNull(cleanSentence);
        ArgumentNullException.ThrowIfNull(wordSpans);
        ArgumentNullException.ThrowIfNull(random);

        if (wordSpans.Count < 3)
            return null;

        return (mutationSlot % MutatorCount) switch
        {
            0 => TryGluedTwoWords(cleanSentence, wordSpans, random, caseId),
            1 => TryShiftedSpaceBoundary(cleanSentence, wordSpans, random, caseId),
            2 => TrySplitWordMidway(cleanSentence, wordSpans, random, caseId),
            3 => TryBottomRowSpacebarBleed(cleanSentence, wordSpans, caseId),
            4 => TryPrefixStutterFragment(cleanSentence, wordSpans, random, caseId),
            5 => TryHtmlNbspLeak(cleanSentence, wordSpans, random, caseId),
            6 => TryMalformedEllipsis(cleanSentence, caseId),
            7 => TryReversedGuillemets(cleanSentence, wordSpans, random, caseId),
            8 => TryGibberishAbstention(cleanSentence, wordSpans, random, caseId),
            9 => TryRealWordNegationSlip(cleanSentence, wordSpans, caseId),
            10 => TryGluedThreeWords(cleanSentence, wordSpans, caseId),
            11 => TryBottomRowAsSpaceInsideWord(cleanSentence, wordSpans, caseId),
            12 => TryMissingCompoundHyphen(cleanSentence, wordSpans, caseId),
            _ => TryGluedWithTypoInLeftWord(cleanSentence, wordSpans, random, caseId)
        };
    }

    public static GeneratedNegativeImmunityCase CreateNegativeCase(string cleanSentence, int index, Random random)
    {
        ArgumentNullException.ThrowIfNull(cleanSentence);
        ArgumentNullException.ThrowIfNull(random);

        if (index % 4 == 0)
        {
            for (int i = 0; i < cleanSentence.Length; i++)
            {
                if (cleanSentence[i] is 'а' or 'е' or 'и' or 'і' or 'ї' or 'о' or 'у' or 'я' or 'ю' or 'є')
                {
                    string stressed = cleanSentence.Insert(i + 1, "\u0301");
                    return new GeneratedNegativeImmunityCase
                    {
                        Id = $"NEG-STRESS-{index:D4}",
                        Category = "StressMarkTransparency",
                        Input = stressed,
                        AllowStyleInfoOnly = true,
                        Tags = ["TYP-M03", "negative-immunity"]
                    };
                }
            }
        }

        return new GeneratedNegativeImmunityCase
        {
            Id = $"NEG-CLEAN-{index:D4}",
            Category = "CleanUkrainianProse",
            Input = cleanSentence,
            AllowStyleInfoOnly = true,
            Tags = ["clean-prose", "negative-immunity"]
        };
    }

    private GeneratedTypoBenchmarkCase? TryGluedTwoWords(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        int idx = random.Next(0, spans.Count - 1);
        (int s1, int l1) = spans[idx];
        (int s2, int l2) = spans[idx + 1];

        if (s2 != s1 + l1 + 1 || sentence[s1 + l1] != ' ' || l1 < 3 || l2 < 3)
            return null;

        string w1 = sentence.Substring(s1, l1);
        string w2 = sentence.Substring(s2, l2);
        string glued = w1 + w2;

        if (_lexicon.Contains(glued.ToLower(UkrainianLexer.UkCulture).AsSpan()))
            return null;

        string mutated = string.Concat(sentence.AsSpan(0, s1), glued, sentence.AsSpan(s2 + l2));
        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-D01",
            Domain = "D",
            SeverityTier = "Core",
            Input = mutated,
            TargetSpanText = glued,
            ExpectedTop1 = $"{w1} {w2}",
            ExpectedRuleId = "UK_UA_SPACING_GLUED_WORDS",
            ExpectedFixKind = "Split",
            MustApplyCleanlyTo = sentence,
            Tags = ["glued-words", "boundary"]
        };
    }

    private GeneratedTypoBenchmarkCase? TryGluedThreeWords(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        string caseId)
    {
        if (spans.Count < 4)
            return null;

        for (int i = 0; i < spans.Count - 2; i++)
        {
            (int s1, int l1) = spans[i];
            (int s2, int l2) = spans[i + 1];
            (int s3, int l3) = spans[i + 2];

            if (s2 != s1 + l1 + 1 || sentence[s1 + l1] != ' ' ||
                s3 != s2 + l2 + 1 || sentence[s2 + l2] != ' ')
            {
                continue;
            }

            if (l1 + l2 + l3 > 20 || l1 > 6 || l2 > 6 || l3 > 8)
                continue;

            string w1 = sentence.Substring(s1, l1);
            string w2 = sentence.Substring(s2, l2);
            string w3 = sentence.Substring(s3, l3);
            string glued = string.Concat(w1, w2, w3);

            if (_lexicon.Contains(glued.ToLower(UkrainianLexer.UkCulture).AsSpan()))
                continue;

            string mutated = string.Concat(sentence.AsSpan(0, s1), glued, sentence.AsSpan(s3 + l3));
            return new GeneratedTypoBenchmarkCase
            {
                Id = caseId,
                ErrorClassId = "TYP-D04",
                Domain = "D",
                SeverityTier = "Hard",
                Input = mutated,
                TargetSpanText = glued,
                ExpectedTop1 = $"{w1} {w2} {w3}",
                ExpectedRuleId = "UK_UA_SPELLING_ERROR",
                ExpectedFixKind = "Split",
                MustApplyCleanlyTo = sentence,
                Tags = ["glued-three-words", "viterbi"]
            };
        }

        return null;
    }

    private GeneratedTypoBenchmarkCase? TryBottomRowAsSpaceInsideWord(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        string caseId)
    {
        for (int i = 0; i < spans.Count - 1; i++)
        {
            (int s1, int l1) = spans[i];
            (int s2, int l2) = spans[i + 1];
            if (s2 != s1 + l1 + 1 || sentence[s1 + l1] != ' ' || l1 < 3 || l2 < 3)
                continue;

            string w1 = sentence.Substring(s1, l1);
            string w2 = sentence.Substring(s2, l2);
            char glueChar = _bottomRowSpaceChars[(i + l1 + l2) % _bottomRowSpaceChars.Length];
            string merged = $"{w1}{glueChar}{w2}";

            if (_lexicon.Contains(merged.ToLower(UkrainianLexer.UkCulture).AsSpan()))
                continue;

            string mutated = string.Concat(sentence.AsSpan(0, s1), merged, sentence.AsSpan(s2 + l2));
            return new GeneratedTypoBenchmarkCase
            {
                Id = caseId,
                ErrorClassId = "TYP-K02",
                Domain = "K",
                SeverityTier = "Hard",
                Input = mutated,
                TargetSpanText = merged,
                ExpectedTop1 = $"{w1} {w2}",
                ExpectedRuleId = "UK_UA_SPELLING_ERROR",
                ExpectedFixKind = "Split",
                MustApplyCleanlyTo = sentence,
                Tags = ["mobile", "bottom-row-as-space"]
            };
        }

        return null;
    }

    private GeneratedTypoBenchmarkCase? TryMissingCompoundHyphen(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        string caseId)
    {
        for (int i = 0; i < spans.Count; i++)
        {
            (int start, int len) = spans[i];
            if (len < 6)
                continue;

            string word = sentence.Substring(start, len);
            int hyphenIdx = word.IndexOf('-');
            if (hyphenIdx <= 1 || hyphenIdx >= word.Length - 2)
                continue;

            string glued = word.Remove(hyphenIdx, 1);
            if (_lexicon.Contains(glued.ToLower(UkrainianLexer.UkCulture).AsSpan()))
                continue;

            string mutated = string.Concat(sentence.AsSpan(0, start), glued, sentence.AsSpan(start + len));
            return new GeneratedTypoBenchmarkCase
            {
                Id = caseId,
                ErrorClassId = "TYP-D13",
                Domain = "D",
                SeverityTier = "Core",
                Input = mutated,
                TargetSpanText = glued,
                ExpectedTop1 = word,
                ExpectedRuleId = "UK_UA_SPELLING_ERROR",
                ExpectedFixKind = "Replace",
                MustApplyCleanlyTo = sentence,
                Tags = ["missing-compound-hyphen"]
            };
        }

        return null;
    }

    private GeneratedTypoBenchmarkCase? TryGluedWithTypoInLeftWord(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        for (int i = 0; i < spans.Count - 1; i++)
        {
            (int s1, int l1) = spans[i];
            (int s2, int l2) = spans[i + 1];
            if (s2 != s1 + l1 + 1 || sentence[s1 + l1] != ' ' || l1 < 5 || l2 < 4)
                continue;

            string w1 = sentence.Substring(s1, l1);
            string w2 = sentence.Substring(s2, l2);
            int dropIdx = random.Next(1, l1 - 1);
            string typoW1 = w1.Remove(dropIdx, 1);
            if (_lexicon.Contains(typoW1.ToLower(UkrainianLexer.UkCulture).AsSpan()))
                continue;

            string glued = typoW1 + w2;
            if (_lexicon.Contains(glued.ToLower(UkrainianLexer.UkCulture).AsSpan()))
                continue;

            string mutated = string.Concat(sentence.AsSpan(0, s1), glued, sentence.AsSpan(s2 + l2));
            return new GeneratedTypoBenchmarkCase
            {
                Id = caseId,
                ErrorClassId = "TYP-H05",
                Domain = "H",
                SeverityTier = "Hard",
                Input = mutated,
                TargetSpanText = glued,
                ExpectedTop1 = $"{w1} {w2}",
                ExpectedRuleId = "UK_UA_SPELLING_ERROR",
                ExpectedFixKind = "Split",
                MustApplyCleanlyTo = sentence,
                Tags = ["chained", "anchored-glued-typo"]
            };
        }

        return null;
    }

    private GeneratedTypoBenchmarkCase? TryShiftedSpaceBoundary(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        int idx = random.Next(0, spans.Count - 1);
        (int s1, int l1) = spans[idx];
        (int s2, int l2) = spans[idx + 1];

        if (s2 != s1 + l1 + 1 || sentence[s1 + l1] != ' ' || l2 < 4)
            return null;

        string w1 = sentence.Substring(s1, l1);
        string w2 = sentence.Substring(s2, l2);
        string shiftedLeft = w1 + w2[0];
        string shiftedRight = w2[1..];

        if (_lexicon.Contains(shiftedLeft.ToLower(UkrainianLexer.UkCulture).AsSpan()) &&
            _lexicon.Contains(shiftedRight.ToLower(UkrainianLexer.UkCulture).AsSpan()))
        {
            return null;
        }

        string broken = $"{shiftedLeft} {shiftedRight}";
        string mutated = string.Concat(sentence.AsSpan(0, s1), broken, sentence.AsSpan(s2 + l2));

        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-D07",
            Domain = "D",
            SeverityTier = "Hard",
            Input = mutated,
            TargetSpanText = broken,
            ExpectedTop1 = $"{w1} {w2}",
            ExpectedRuleId = "UK_UA_SPACING_SHIFTED_BOUNDARY",
            ExpectedFixKind = "Merge",
            MustApplyCleanlyTo = sentence,
            Tags = ["shifted-space", "boundary"]
        };
    }

    private GeneratedTypoBenchmarkCase? TrySplitWordMidway(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        var eligible = new List<(int Start, int Length)>();
        for (int i = 0; i < spans.Count; i++)
        {
            if (spans[i].Length >= 6)
                eligible.Add(spans[i]);
        }

        if (eligible.Count == 0)
            return null;

        (int start, int len) = eligible[random.Next(eligible.Count)];
        string word = sentence.Substring(start, len);
        int cut = len / 2;
        string left = word[..cut];
        string right = word[cut..];

        if (_lexicon.Contains(left.ToLower(UkrainianLexer.UkCulture).AsSpan()) &&
            _lexicon.Contains(right.ToLower(UkrainianLexer.UkCulture).AsSpan()))
        {
            return null;
        }

        string split = $"{left} {right}";
        string mutated = string.Concat(sentence.AsSpan(0, start), split, sentence.AsSpan(start + len));

        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-D06",
            Domain = "D",
            SeverityTier = "Core",
            Input = mutated,
            TargetSpanText = split,
            ExpectedTop1 = word,
            ExpectedRuleId = "UK_UA_SPACING_SPLIT_WORD",
            ExpectedFixKind = "Merge",
            MustApplyCleanlyTo = sentence,
            Tags = ["split-word", "boundary"]
        };
    }

    private GeneratedTypoBenchmarkCase? TryBottomRowSpacebarBleed(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        string caseId)
    {
        for (int i = 0; i < spans.Count; i++)
        {
            (int start, int len) = spans[i];
            if (len < 6)
                continue;

            string word = sentence.Substring(start, len);
            for (int c = 2; c < len - 2; c++)
            {
                if (Array.IndexOf(_bottomRowSpaceChars, char.ToLower(word[c], UkrainianLexer.UkCulture)) < 0)
                    continue;

                string left = word[..c];
                string right = word[(c + 1)..];
                if (_lexicon.Contains(left.ToLower(UkrainianLexer.UkCulture).AsSpan()) &&
                    _lexicon.Contains(right.ToLower(UkrainianLexer.UkCulture).AsSpan()))
                {
                    continue;
                }

                string bled = $"{left} {right}";
                string mutated = string.Concat(sentence.AsSpan(0, start), bled, sentence.AsSpan(start + len));
                return new GeneratedTypoBenchmarkCase
                {
                    Id = caseId,
                    ErrorClassId = "TYP-K01",
                    Domain = "K",
                    SeverityTier = "Hard",
                    Input = mutated,
                    TargetSpanText = bled,
                    ExpectedTop1 = word,
                    ExpectedRuleId = "UK_UA_SPACING_SPLIT_WORD",
                    ExpectedFixKind = "Merge",
                    MustApplyCleanlyTo = sentence,
                    Tags = ["mobile", "spacebar-bleed"]
                };
            }
        }

        return null;
    }

    private GeneratedTypoBenchmarkCase? TryPrefixStutterFragment(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        var eligible = new List<(int Start, int Length)>();
        for (int i = 0; i < spans.Count; i++)
        {
            if (spans[i].Length >= 6)
                eligible.Add(spans[i]);
        }

        if (eligible.Count == 0)
            return null;

        (int start, int len) = eligible[random.Next(eligible.Count)];
        string word = sentence.Substring(start, len);
        string prefix = word[..3];

        if (_lexicon.Contains(prefix.ToLower(UkrainianLexer.UkCulture).AsSpan()))
            return null;

        string stutter = $"{prefix} {word}";
        string mutated = string.Concat(sentence.AsSpan(0, start), stutter, sentence.AsSpan(start + len));

        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-M12",
            Domain = "M",
            SeverityTier = "Core",
            Input = mutated,
            TargetSpanText = stutter,
            ExpectedTop1 = word,
            ExpectedRuleId = "UK_UA_SPACING_STUTTER_FRAGMENT",
            ExpectedFixKind = "Merge",
            MustApplyCleanlyTo = sentence,
            Tags = ["prefix-stutter"]
        };
    }

    private static GeneratedTypoBenchmarkCase? TryHtmlNbspLeak(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        int idx = random.Next(0, spans.Count - 1);
        int spacePos = spans[idx].Start + spans[idx].Length;
        if (spacePos >= sentence.Length || sentence[spacePos] != ' ')
            return null;

        string mutated = string.Concat(sentence.AsSpan(0, spacePos), "&nbsp;", sentence.AsSpan(spacePos + 1));
        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-M02",
            Domain = "M",
            SeverityTier = "Core",
            Input = mutated,
            TargetSpanText = "&nbsp;",
            ExpectedTop1 = " ",
            ExpectedRuleId = "UK_UA_ARTIFACT_HTML_ENTITY",
            ExpectedFixKind = "Replace",
            MustApplyCleanlyTo = sentence,
            Tags = ["html-entity"]
        };
    }

    private static GeneratedTypoBenchmarkCase? TryMalformedEllipsis(string sentence, string caseId)
    {
        if (!sentence.EndsWith('.'))
            return null;

        string mutated = sentence + "...";
        string expected = sentence + "..";
        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-E04",
            Domain = "E",
            SeverityTier = "Core",
            Input = mutated,
            TargetSpanText = "....",
            ExpectedTop1 = "...",
            ExpectedRuleId = "UK_UA_PUNCT_MALFORMED_ELLIPSIS",
            ExpectedFixKind = "Replace",
            MustApplyCleanlyTo = expected,
            Tags = ["punctuation", "ellipsis"]
        };
    }

    private static GeneratedTypoBenchmarkCase? TryReversedGuillemets(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        if (sentence.Contains('«') || sentence.Contains('»'))
            return null;

        (int start, int len) = spans[random.Next(1, spans.Count - 1)];
        int before = start - 1;
        int after = start + len;
        if (before < 0 || after >= sentence.Length || sentence[before] != ' ' || sentence[after] != ' ')
            return null;

        string word = sentence.Substring(start, len);
        string reversed = $"»{word}«";
        string fixedQuoted = $"«{word}»";
        string mutated = string.Concat(sentence.AsSpan(0, start), reversed, sentence.AsSpan(start + len));
        string expectedSentence = string.Concat(sentence.AsSpan(0, start), fixedQuoted, sentence.AsSpan(start + len));

        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-L02",
            Domain = "L",
            SeverityTier = "Core",
            Input = mutated,
            TargetSpanText = reversed,
            ExpectedTop1 = "«»",
            ExpectedRuleId = "UK_UA_PUNCT_REVERSED_OR_MIXED_QUOTES",
            ExpectedFixKind = "Replace",
            MustApplyCleanlyTo = expectedSentence,
            Tags = ["quotes", "reversed-guillemets"]
        };
    }

    private static GeneratedTypoBenchmarkCase TryGibberishAbstention(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        Random random,
        string caseId)
    {
        (int start, int len) = spans[random.Next(1, spans.Count)];
        string mash = _gibberishSamples[random.Next(_gibberishSamples.Length)];
        string mutated = string.Concat(sentence.AsSpan(0, start), mash, sentence.AsSpan(start + len));

        return new GeneratedTypoBenchmarkCase
        {
            Id = caseId,
            ErrorClassId = "TYP-M11",
            Domain = "M",
            SeverityTier = "Abstention",
            Input = mutated,
            TargetSpanText = mash,
            ExpectedTop1 = null,
            ExpectAbstention = true,
            ExpectedRuleId = "UK_UA_SPELLING_UNKNOWN_WORD",
            VerifyConvergence = false,
            Tags = ["gibberish", "abstention"]
        };
    }

    private GeneratedTypoBenchmarkCase? TryRealWordNegationSlip(
        string sentence,
        IReadOnlyList<(int Start, int Length)> spans,
        string caseId)
    {
        for (int i = 0; i < spans.Count - 1; i++)
        {
            string word = sentence.Substring(spans[i].Start, spans[i].Length);
            if (!string.Equals(word, "не", StringComparison.Ordinal))
                continue;

            string nextWord = sentence.Substring(spans[i + 1].Start, spans[i + 1].Length).ToLower(UkrainianLexer.UkCulture);
            if (!IsStrictlyFiniteVerb(nextWord))
                continue;

            string mutated = string.Concat(
                sentence.AsSpan(0, spans[i].Start),
                "на",
                sentence.AsSpan(spans[i].Start + spans[i].Length));

            return new GeneratedTypoBenchmarkCase
            {
                Id = caseId,
                ErrorClassId = "TYP-I06",
                Domain = "I",
                SeverityTier = "RealWord",
                Input = mutated,
                TargetSpanText = "на",
                ExpectedTop1 = "не",
                ExpectedRuleId = "UK_UA_SPELLING_REAL_WORD",
                ExpectedFixKind = "Replace",
                MustApplyCleanlyTo = sentence,
                Tags = ["real-word", "negation"]
            };
        }

        return null;
    }

    private bool IsStrictlyFiniteVerb(string wordLower)
    {
        IReadOnlyList<MorphologicalEntry> entries = _lexicon.Analyze(wordLower);
        if (entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag { PartOfSpeech: PartOfSpeech.Verb } tag)
                return false;

            if (tag.Tense == GrammarTense.None)
                return false;
        }

        return true;
    }
}
