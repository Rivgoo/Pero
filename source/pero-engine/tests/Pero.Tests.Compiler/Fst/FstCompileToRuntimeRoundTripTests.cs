using System.Globalization;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Engine.Data.Fst;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class FstCompileToRuntimeRoundTripTests
{
    private static readonly string[] _ukrainianSampleDictionary =
    [
        "книга книга noun:v_naz:f:s",
        "книги книга noun:v_rod:f:s",
        "книги книга noun:v_naz:p",
        "книгу книга noun:v_zna:f:s",
        "книзі книга noun:v_mis:f:s",
        "м’яч мʼяч noun:v_naz:m:s",
        "м'яча м'яч noun:v_rod:m:s",
        "по-українськи по-українськи adv",
        "був бути verb:past:m",
        "є бути verb:pres",
        "читаю читати verb:pres:1:s",
        "читаєш читати verb:pres:2:s",
        "читати читати verb:inf"
    ];

    [Fact]
    public async Task CompileThenLoadSyncAndAsync_PreservesAllEntriesLemmasTagsFrequenciesAndParadigms()
    {
        var plugin = new StubMorphologyCompilerPlugin();
        var compiler = new FstSuffixDictionaryCompilerFacade(
            new FstSuffixDictionaryParser(plugin),
            new FstSerializer());

        CultureInfo ukCulture = CultureInfo.GetCultureInfo("uk-UA");
        var options = new FstBuildOptions(
            LanguageCode.UkUa,
            skipMalformedLines: false,
            lowercaseEntries: true,
            normalizationCulture: ukCulture,
            normalizeApostrophes: true);

        var frequencies = new Dictionary<string, byte>(StringComparer.Ordinal)
        {
            ["книга"] = 29,
            ["книги"] = 22,
            ["м'яч"] = 18,
            ["є"] = 31,
            ["по-українськи"] = 14
        };

        using var compiledStream = new MemoryStream();
        FstBuildStatistics buildStats = compiler.Compile(_ukrainianSampleDictionary, compiledStream, options, frequencies).AssertSuccess();
        byte[] binaryBytes = compiledStream.ToArray();

        using var syncRead = new MemoryStream(binaryBytes);
        FstMorphologicalLexicon<SyntheticMorphologyTag> syncLexicon =
            FstMorphologicalLexicon.Load(syncRead, new SyntheticMorphologyDecoder(), LanguageCode.UkUa).AssertSuccess();

        using var asyncRead = new MemoryStream(binaryBytes);
        FstMorphologicalLexicon<SyntheticMorphologyTag> asyncLexicon =
            (await FstMorphologicalLexicon.LoadAsync(asyncRead, new SyntheticMorphologyDecoder(), LanguageCode.UkUa)).AssertSuccess();

        foreach (FstMorphologicalLexicon<SyntheticMorphologyTag> lexicon in new[] { syncLexicon, asyncLexicon })
        {
            lexicon.Metadata.Language.Should().Be(LanguageCode.UkUa);
            lexicon.Metadata.FormatVersion.Should().Be(2);
            lexicon.Metadata.EntryCount.Should().Be(buildStats.EntryCount);
            lexicon.Metadata.LemmaCount.Should().Be(buildStats.LemmaCount);

            lexicon.Contains("по-українськи".AsSpan()).Should().BeTrue();
            lexicon.Contains("м'яч".AsSpan()).Should().BeTrue();
            lexicon.Contains("м’яч".AsSpan()).Should().BeFalse("compiler canonicalized apostrophes to straight U+0027");
            lexicon.Contains("невідоме".AsSpan()).Should().BeFalse();

            lexicon.TryGetFrequencyAndTags("книги".AsSpan(), out byte книгиFreq, out SyntheticMorphologyTag[] книгиTags).Should().BeTrue();
            книгиFreq.Should().Be(22);
            книгиTags.Should().HaveCount(2);
            книгиTags.Select(static t => t.ToString()).Should().BeEquivalentTo("noun:v_rod:f:s", "noun:v_naz:p");

            lexicon.TryGetFrequencyAndTags("є".AsSpan(), out byte yeFreq, out SyntheticMorphologyTag[] yeTags).Should().BeTrue();
            yeFreq.Should().Be(31);
            yeTags.Should().ContainSingle().Which.PartOfSpeech.Should().Be("verb");

            IReadOnlyList<MorphologicalEntry> analyses = lexicon.Analyze("був");
            analyses.Should().ContainSingle();
            analyses[0].Lemma.Should().Be("бути");
            analyses[0].Tag.Should().Be(new SyntheticMorphologyTag("verb", "past:m"));

            IReadOnlyList<WordForm<SyntheticMorphologyTag>> paradigm = lexicon.GetAllForms("книга");
            paradigm.Should().HaveCount(5);
            paradigm.Select(static f => f.Form).Should().BeEquivalentTo("книга", "книги", "книги", "книгу", "книзі");

            IReadOnlyList<WordForm<SyntheticMorphologyTag>> verbParadigm = lexicon.GetAllForms("бути");
            verbParadigm.Select(static f => f.Form).Should().BeEquivalentTo("був", "є");
        }
    }
}
