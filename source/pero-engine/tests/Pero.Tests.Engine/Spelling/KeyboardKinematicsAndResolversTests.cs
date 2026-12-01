using System.Buffers;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Engine.Data.Anagrams;
using Pero.Engine.Data.Fst;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Classification;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Kinematics;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Resolvers;
using Pero.Engine.Spelling.SymSpell;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.Engine.Spelling;

public sealed class KeyboardKinematicsAndResolversTests
{
    [Fact]
    public void SafePenaltyMatrix_WithKeyGeometries_ComputesAnisotropicDistancesHandsNeighborsShiftsAndCollinearity()
    {
        SafePenaltyMatrix matrix = BuildUkKinematicsMatrix();
        KeyboardKinematicsTable kin = matrix.Kinematics;

        kin.HasBiomechanics.Should().BeTrue();
        matrix.IsCrossHand('а', 'д').Should().BeTrue("а is Left Hand, д is Right Hand");
        matrix.IsCrossHand('а', 'в').Should().BeFalse("а and в are both Left Hand");
        matrix.IsPhysicalNeighbor('и', 'м').Should().BeTrue();
        matrix.IsPhysicalNeighbor('ф', 'є').Should().BeFalse();

        kin.IsSameFinger(matrix.GetCharIndex('к'), matrix.GetCharIndex('а')).Should().BeTrue();

        int fIdx = matrix.GetCharIndex('ф');
        int iIdx = matrix.GetCharIndex('і');
        int vIdx = matrix.GetCharIndex('в');
        kin.GetShiftRight(fIdx).Should().Be(iIdx);
        kin.GetShiftRight(iIdx).Should().Be(vIdx);
        kin.GetShiftLeft(vIdx).Should().Be(iIdx);

        matrix.IsCollinearGlideArtifact('ф', 'і', 'в').Should().BeTrue();
        matrix.IsCollinearGlideArtifact('ф', 'я', 'в').Should().BeFalse();

        float nearMsd = TrajectorySimilarityScorer.ComputeNormalizedMsd("прівіт".AsSpan(), "привіт".AsSpan(), matrix);
        float farMsd = TrajectorySimilarityScorer.ComputeNormalizedMsd("прєвіт".AsSpan(), "привіт".AsSpan(), matrix);
        nearMsd.Should().BeLessThan(farMsd);

        matrix.GetSubstitutionCost('ґ', '\'').Should().Be(0.14f);
        matrix.GetSubstitutionCost('а', 'о').Should().BeLessThanOrEqualTo(0.48f);
    }

    [Fact]
    public void TypoSignalClassifier_ExtractsElongationRepeatedSyllableAndEdgeSignalsZeroAlloc()
    {
        var profile = new TypoSignalClassifierProfile
        {
            ForeignScriptChars = SearchValues.Create("ыэъё"),
            LeftEdgeNoiseChars = SearchValues.Create("яф"),
            RightEdgeNoiseChars = SearchValues.Create("ює")
        };
        var classifier = new TypoSignalClassifier(profile);

        TypoSignalProfile rle = classifier.Classify("шоооо".AsSpan());
        rle.HasSignal(TypoSignalFlags.HasElongationRun3Plus).Should().BeTrue();
        rle.MaxRunLength.Should().Be(4);

        TypoSignalProfile stutter = classifier.Classify("систематитизувати".AsSpan());
        stutter.HasSignal(TypoSignalFlags.HasRepeatedSyllable).Should().BeTrue();

        TypoSignalProfile ru = classifier.Classify("украына".AsSpan(), TokenTraits.ContainsRussianOnlyCyrillic);
        ru.HasSignal(TypoSignalFlags.HasRussianOnlyCyrillic).Should().BeTrue();

        TypoSignalProfile edge = classifier.Classify("япривітю".AsSpan());
        edge.HasSignal(TypoSignalFlags.HasLeftEdgeNoiseCandidate).Should().BeTrue();
        edge.HasSignal(TypoSignalFlags.HasRightEdgeNoiseCandidate).Should().BeTrue();
    }

    [Fact]
    public void RunLengthElongationResolver_CollapsesDirectMultiRunAndEmitsChainedSkeleton()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("шо", "шо", new SyntheticMorphologyTag("intj"), 18)
            .Add("привіт", "привіт", new SyntheticMorphologyTag("intj"), 26)
            .Add("життя", "життя", new SyntheticMorphologyTag("noun"), 28);

        var resolver = new RunLengthElongationResolver<SyntheticMorphologyTag>(lexicon);

        RleResolutionResult<SyntheticMorphologyTag> sho = resolver.Resolve("шоооо".AsSpan());
        sho.DirectMatches.Should().ContainSingle().Which.Word.Should().Be("шо");
        sho.ChainedSkeleton.Should().BeNull();

        RleResolutionResult<SyntheticMorphologyTag> multi = resolver.Resolve("прииивіііт".AsSpan());
        multi.DirectMatches.Should().ContainSingle().Which.Word.Should().Be("привіт");

        RleResolutionResult<SyntheticMorphologyTag> geminate = resolver.Resolve("жииитттттяяя".AsSpan());
        geminate.DirectMatches.Should().ContainSingle().Which.Word.Should().Be("життя");

        RleResolutionResult<SyntheticMorphologyTag> chained = resolver.Resolve("привуууут".AsSpan());
        chained.DirectMatches.Should().BeEmpty();
        chained.ChainedSkeleton.Should().Be("привут");
    }

    [Fact]
    public void AnagramKeyboardShiftSyllableStutterAndFatFingerPruner_RecoverComplexMultiEditTypos()
    {
        SafePenaltyMatrix matrix = BuildUkKinematicsMatrix();
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa)
            .Add("систематизувати", "систематизувати", new SyntheticMorphologyTag("verb"), 24)
            .Add("програмування", "програмування", new SyntheticMorphologyTag("noun"), 25)
            .Add("валідації", "валідація", new SyntheticMorphologyTag("noun"), 22)
            .Add("привіт", "привіт", new SyntheticMorphologyTag("intj"), 26)
            .Add("фівф", "фівф", new SyntheticMorphologyTag("noun"), 15);

        using MemoryStream anagramStream = new SyntheticAnagramStreamBuilder(LanguageCode.UkUa)
            .AddWords("систематизувати", "програмування")
            .BuildCompressedStream();
        AnagramIndex anagramIndex = AnagramIndex.Load(anagramStream, LanguageCode.UkUa).AssertSuccess();
        var anagramResolver = new AnagramCandidateResolver<SyntheticMorphologyTag>(anagramIndex, lexicon);

        var anagramHits = new List<CorrectionCandidate<SyntheticMorphologyTag>>();
        anagramResolver.CollectCandidates("стисематизувати".AsSpan(), anagramHits);
        anagramHits.Should().ContainSingle().Which.Word.Should().Be("систематизувати");
        AnagramCandidateResolver<SyntheticMorphologyTag>.ComputeKendallTauInversions("сисетматизувати".AsSpan(), "систематизувати".AsSpan())
            .Should().Be(1);

        anagramHits.Clear();
        anagramResolver.CollectCandidates("стисематизуввати".AsSpan(), anagramHits);
        anagramHits.Should().ContainSingle().Which.Word.Should().Be("систематизувати");

        var shiftResolver = new KeyboardShiftResolver<SyntheticMorphologyTag>(lexicon, matrix);
        var shiftHits = new List<CorrectionCandidate<SyntheticMorphologyTag>>();
        shiftResolver.CollectCandidates("іваі".AsSpan(), shiftHits);
        shiftHits.Should().Contain(c => c.Word == "фівф");

        var stutterResolver = new SyllableStutterResolver<SyntheticMorphologyTag>(lexicon);
        var stutterHits = new List<CorrectionCandidate<SyntheticMorphologyTag>>();
        stutterResolver.CollectCandidates("систематитизувати".AsSpan(), stutterHits);
        stutterHits.Should().Contain(c => c.Word == "систематизувати");

        stutterHits.Clear();
        stutterResolver.CollectCandidates("програмуваннявання".AsSpan(), stutterHits);
        stutterHits.Should().Contain(c => c.Word == "програмування");

        var symSpell = new VirtualSymSpellEngine<SyntheticMorphologyTag>(lexicon, matrix);
        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> crossHand = symSpell.GetCandidates("валіадції");
        crossHand.Should().ContainSingle().Which.EditDistance.Should().BeApproximately(0.28f, 1e-4f);

        IReadOnlyList<CorrectionCandidate<SyntheticMorphologyTag>> pruned = symSpell.GetFatFingerPrunedCandidates("смистемватизувати");
        pruned.Should().ContainSingle().Which.Word.Should().Be("систематизувати");
    }

    [Fact]
    public void OmissionCandidateResolver_AndTwoPhaseFuzzyMatcher_RecoverMultiOmissionsAndOmissionPlusPhoneticSub()
    {
        SafePenaltyMatrix matrix = BuildUkKinematicsMatrix();
        using MemoryStream stream = new SyntheticFstStreamBuilder(LanguageCode.UkUa)
            .AddEntry("вони", "вони", new SyntheticMorphologyTag("pron"), 31)
            .AddEntry("вови", "вова", new SyntheticMorphologyTag("noun"), 25)
            .AddEntry("вивід", "вивід", new SyntheticMorphologyTag("noun"), 25)
            .AddEntry("привіт", "привіт", new SyntheticMorphologyTag("intj"), 26)
            .AddEntry("править", "правити", new SyntheticMorphologyTag("verb"), 28)
            .AddEntry("університет", "університет", new SyntheticMorphologyTag("noun"), 24)
            .AddEntry("поміщалося", "поміщатися", new SyntheticMorphologyTag("verb"), 20)
            .AddEntry("життя", "життя", new SyntheticMorphologyTag("noun"), 28)
            .BuildCompressedStream();

        FstMorphologicalLexicon<SyntheticMorphologyTag> lexicon =
            FstMorphologicalLexicon.Load(stream, new SyntheticMorphologyDecoder(), LanguageCode.UkUa).AssertSuccess();

        var omissionResolver = new OmissionCandidateResolver<SyntheticMorphologyTag>(lexicon, matrix);
        var hits = new List<CorrectionCandidate<SyntheticMorphologyTag>>();

        // Pure multi-omission ("унврстет" -> "університет") & initial omission ("ніверситет" -> "університет")
        omissionResolver.CollectCandidates("унврстет".AsSpan(), hits);
        hits.Select(static c => c.Word).Should().Contain("університет");

        hits.Clear();
        omissionResolver.CollectCandidates("ніверситет".AsSpan(), hits);
        hits.Select(static c => c.Word).Should().Contain("університет");

        // Omission + phonetic sub ("првит" -> "привіт") must never be starved by 2-omission ("править")
        hits.Clear();
        omissionResolver.CollectCandidates("првит".AsSpan(), hits);
        hits.Select(static c => c.Word).Should().Contain("привіт");
        hits.OrderBy(static c => c.BaseScore).First().Word.Should().Be("привіт");

        // Two-Phase Anchor-First FuzzyMatcher must never let 'в' subtrees starve 'п'
        var fuzzy = new ThreadSafeFuzzyMatcher<SyntheticMorphologyTag>(
            lexicon,
            matrix,
            new FuzzySearchOptions(maxResults: 5, maxInitialDistance: 2.0f, maxNodesVisited: 500));

        fuzzy.Suggest("првит").Select(static c => c.Word).Should().Contain("привіт");
        fuzzy.Suggest("помащілося").Select(static c => c.Word).Should().Contain("поміщалося");
    }

    [Fact]
    public void FstMorphologicalLexicon_EnumerateSurfaceForms_StreamsEveryEntryWithFrequency()
    {
        using MemoryStream stream = new SyntheticFstStreamBuilder(LanguageCode.UkUa)
            .AddEntry("книга", "noun", "", 28)
            .AddEntry("книги", "noun", "", 22)
            .AddEntry("читати", "verb", "", 25)
            .BuildCompressedStream();

        FstMorphologicalLexicon<SyntheticMorphologyTag> lexicon =
            FstMorphologicalLexicon.Load(stream, new SyntheticMorphologyDecoder(), LanguageCode.UkUa).AssertSuccess();

        (string Word, byte Frequency)[] enumerated = lexicon.EnumerateSurfaceForms().ToArray();
        enumerated.Should().BeEquivalentTo([
            ("книга", (byte)28),
            ("книги", (byte)22),
            ("читати", (byte)25)
        ]);
    }

    private static SafePenaltyMatrix BuildUkKinematicsMatrix()
    {
        char[] alphabet =
        [
            'а', 'б', 'в', 'г', 'ґ', 'д', 'е', 'є', 'ж', 'з', 'и', 'і', 'ї', 'й', 'к',
            'л', 'м', 'н', 'о', 'п', 'р', 'с', 'т', 'у', 'ф', 'х', 'ц', 'ч', 'ш', 'щ',
            'ь', 'ю', 'я', '\''
        ];

        var geometries = new Dictionary<char, KeyboardKeyGeometry>
        {
            ['й'] = new(0.0f, 0.0f, false, 0, 'з'),
            ['ц'] = new(1.0f, 0.0f, false, 1, 'щ'),
            ['у'] = new(2.0f, 0.0f, false, 2, 'ш'),
            ['к'] = new(3.0f, 0.0f, false, 3, 'г'),
            ['е'] = new(4.0f, 0.0f, false, 3, 'н'),
            ['н'] = new(5.0f, 0.0f, true, 4, 'е'),
            ['г'] = new(6.0f, 0.0f, true, 4, 'к'),
            ['ш'] = new(7.0f, 0.0f, true, 5, 'у'),
            ['щ'] = new(8.0f, 0.0f, true, 6, 'ц'),
            ['з'] = new(9.0f, 0.0f, true, 7, 'й'),
            ['х'] = new(10.0f, 0.0f, true, 7),
            ['ї'] = new(11.0f, 0.0f, true, 7),
            ['ф'] = new(0.25f, 1.0f, false, 0, 'ж'),
            ['і'] = new(1.25f, 1.0f, false, 1, 'д'),
            ['в'] = new(2.25f, 1.0f, false, 2, 'л'),
            ['а'] = new(3.25f, 1.0f, false, 3, 'о'),
            ['п'] = new(4.25f, 1.0f, false, 3, 'р'),
            ['р'] = new(5.25f, 1.0f, true, 4, 'п'),
            ['о'] = new(6.25f, 1.0f, true, 4, 'а'),
            ['л'] = new(7.25f, 1.0f, true, 5, 'в'),
            ['д'] = new(8.25f, 1.0f, true, 6, 'і'),
            ['ж'] = new(9.25f, 1.0f, true, 7, 'ф'),
            ['є'] = new(10.25f, 1.0f, true, 7),
            ['ґ'] = new(11.25f, 1.0f, true, 7),
            ['я'] = new(0.75f, 2.0f, false, 0, 'ю'),
            ['ч'] = new(1.75f, 2.0f, false, 1, 'б'),
            ['с'] = new(2.75f, 2.0f, false, 2, 'ь'),
            ['м'] = new(3.75f, 2.0f, false, 3, 'т'),
            ['и'] = new(4.75f, 2.0f, false, 3, 'т'),
            ['т'] = new(5.75f, 2.0f, true, 4, 'и'),
            ['ь'] = new(6.75f, 2.0f, true, 4, 'с'),
            ['б'] = new(7.75f, 2.0f, true, 5, 'ч'),
            ['ю'] = new(8.75f, 2.0f, true, 6, 'я'),
            ['\''] = new(-0.75f, -1.0f, false, 0)
        };

        return SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = alphabet,
            KeyGeometries = geometries,
            CrossOsDiacriticPairs = [('ґ', '\''), ('і', 'ї'), ('е', 'є'), ('г', 'ґ')],
            PhoneticPairs = [('е', 'и'), ('і', 'и')],
            Vowels = new HashSet<char> { 'а', 'е', 'є', 'и', 'і', 'ї', 'о', 'у', 'ю', 'я' },
            InsertionCostOverrides = new Dictionary<char, float> { ['\''] = 0.10f, ['ь'] = 0.40f, ['й'] = 0.40f },
            NonNeighborSubstitutionPenalty = 0.16f,
            VowelInsertionCost = 0.42f,
            ConsonantInsertionCost = 0.52f
        }).AssertSuccess();
    }
}
