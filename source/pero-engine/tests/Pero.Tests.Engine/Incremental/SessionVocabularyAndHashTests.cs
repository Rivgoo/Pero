using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Incremental;
using Pero.Engine.Pipeline;

namespace Pero.Tests.Engine.Incremental;

public sealed class SessionVocabularyAndHashTests
{
    [Fact]
    public void Fnv1aHash_ProducesDeterministic32And64BitDigestsAcrossUkrainianText()
    {
        const string sample = "Українська морфологія та м'яч 🚀";
        uint h32A = Fnv1aHash.Compute32(sample.AsSpan());
        uint h32B = Fnv1aHash.Compute32(sample.AsSpan());
        ulong h64A = Fnv1aHash.Compute64(sample.AsSpan());

        h32A.Should().Be(h32B).And.NotBe(0u);
        h64A.Should().NotBe(Fnv1aHash.Compute64("Українська морфологія та м’яч 🚀".AsSpan()));
    }

    [Fact]
    public void SessionVocabularyIndex_TracksReferenceCountsAccuratelyAcrossChunkMutations()
    {
        var index = new SessionVocabularyIndex();
        index.AddWords(["книга", "слово"]);
        index.AddWords(["книга", "мова"]);

        index.ValidWordCount.Should().Be(3);
        index.ContainsValidWord("КНИГА").Should().BeTrue();
        index.ContainsValidWord("слово").Should().BeTrue();

        index.RemoveWords(["книга", "слово"]);
        index.ContainsValidWord("книга").Should().BeTrue("refcount should still be 1");
        index.ContainsValidWord("слово").Should().BeFalse();

        index.RemoveWords(["книга"]);
        index.ContainsValidWord("книга").Should().BeFalse();

        index.Clear();
        index.ValidWordCount.Should().Be(0);
    }

    [Fact]
    public void ProfileHashCalculator_IsOrderIndependentForSetsAndMaps()
    {
        var p1 = new AnalysisProfile(
            disabledRules: new HashSet<RuleId> { new("R1"), new("R2") },
            disabledCategories: new HashSet<DiagnosticCategory> { DiagnosticCategory.Style, DiagnosticCategory.Grammar },
            severityOverrides: new Dictionary<RuleId, DiagnosticSeverity>
            {
                [new("R3")] = DiagnosticSeverity.Error,
                [new("R4")] = DiagnosticSeverity.Info
            },
            sessionIgnoredWords: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Alpha", "Beta" },
            maxSuggestionsPerDiagnostic: 4);

        var p2 = new AnalysisProfile(
            disabledRules: new HashSet<RuleId> { new("R2"), new("R1") },
            disabledCategories: new HashSet<DiagnosticCategory> { DiagnosticCategory.Grammar, DiagnosticCategory.Style },
            severityOverrides: new Dictionary<RuleId, DiagnosticSeverity>
            {
                [new("R4")] = DiagnosticSeverity.Info,
                [new("R3")] = DiagnosticSeverity.Error
            },
            sessionIgnoredWords: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "BETA", "alpha" },
            maxSuggestionsPerDiagnostic: 4);

        ProfileHashCalculator.ComputeProfileHash(p1).Should().Be(ProfileHashCalculator.ComputeProfileHash(p2));

        var userLexicon = new InMemoryUserLexicon();
        ulong s0 = ProfileHashCalculator.ComputeUserLexiconStamp(userLexicon);
        userLexicon.Add("Docker");
        ulong s1 = ProfileHashCalculator.ComputeUserLexiconStamp(userLexicon);
        s1.Should().NotBe(s0);
    }

    [Fact]
    public void IncrementalSessionStore_EnforcesBoundedLruCapacityAndTouchesActiveSessions()
    {
        var pipeline = new CompiledPipeline([]);
        var store = new IncrementalSessionStore(pipeline, new Dictionary<RuleId, RuleDescriptor>(), maxSessions: 2);

        store.GetOrCreate("s1");
        store.GetOrCreate("s2");
        store.TryGet("s1").Should().NotBeNull(); // Promotes s1 so s2 becomes oldest

        store.GetOrCreate("s3"); // Evicts s2!
        store.Count.Should().Be(2);
        store.TryGet("s2").Should().BeNull();
        store.TryGet("s1").Should().NotBeNull();
        store.TryGet("s3").Should().NotBeNull();

        store.Clear();
        store.Count.Should().Be(0);
    }
}
