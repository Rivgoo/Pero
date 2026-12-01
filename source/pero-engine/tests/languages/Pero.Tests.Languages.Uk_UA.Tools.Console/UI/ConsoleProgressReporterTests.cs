using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tests.Languages.Uk_UA.Tools.Console.Fixtures;
using Pero.Tools.Compiler.Models;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.UI;

[Collection(SequentialConsoleCollection.Name)]
public sealed class ConsoleProgressReporterTests
{
    [Fact]
    public void PhaseWeightFactories_SumToOneAcrossAllConfiguredPhases()
    {
        IReadOnlyDictionary<string, double> ngramWeights = ConsoleProgressReporter.CreateNgramPhaseWeights();
        ngramWeights.Values.Sum().Should().BeApproximately(1.0d, 1e-9);
        ngramWeights.Should().ContainKeys(
            nameof(NgramBuildPhase.CountingCorpus),
            nameof(NgramBuildPhase.MergingBigrams),
            nameof(NgramBuildPhase.MergingTrigrams),
            nameof(NgramBuildPhase.WritingBinary));

        IReadOnlyDictionary<string, double> fstWithCorpus = ConsoleProgressReporter.CreateFstPhaseWeights(includeCorpusFrequencies: true);
        fstWithCorpus.Values.Sum().Should().BeApproximately(1.0d, 1e-9);
        fstWithCorpus.Should().HaveCount(8);

        IReadOnlyDictionary<string, double> fstOnly = ConsoleProgressReporter.CreateFstPhaseWeights(includeCorpusFrequencies: false);
        fstOnly.Values.Sum().Should().BeApproximately(1.0d, 1e-9);
        fstOnly.Should().HaveCount(7);

        IReadOnlyDictionary<string, double> testGenWeights = ConsoleProgressReporter.CreateTestGenerationPhaseWeights();
        testGenWeights.Values.Sum().Should().BeApproximately(1.0d, 1e-9);
        testGenWeights.Should().HaveCount(2);

        ((Action)(() => _ = new ConsoleProgressReporter(null!))).Should().ThrowExactly<ArgumentNullException>();
    }

    [Fact]
    public void Report_CorpusFstNgramAndTestGenerationPhases_RenderExpectedProgressSummaries()
    {
        TextWriter originalOut = System.Console.Out;
        using var fstWriter = new StringWriter();
        using var ngramWriter = new StringWriter();
        using var testGenWriter = new StringWriter();

        try
        {
            // 1. FST Reporter
            System.Console.SetOut(fstWriter);
            var fstReporter = new ConsoleProgressReporter(
                ConsoleProgressReporter.CreateFstPhaseWeights(includeCorpusFrequencies: true),
                hasCorpusFrequencyStep: true);

            fstReporter.Report(new CorpusProgress(1, 2, 1024, 2048, 64 * 1024 * 1024));
            foreach (FstBuildPhase phase in Enum.GetValues<FstBuildPhase>())
                fstReporter.Report(new FstBuildProgress(phase, 50, 100, 64 * 1024 * 1024));

            string fstOutput = fstWriter.ToString();
            fstOutput.Should().Contain("Counting Corpus Frequencies");
            fstOutput.Should().Contain("Parsing Dictionary & Rules");
            fstOutput.Should().Contain("Deduplicating Paradigms");
            fstOutput.Should().Contain("Building Forward DAWG");
            fstOutput.Should().Contain("Serializing Forward FST");
            fstOutput.Should().Contain("Building Lemma DAWG");
            fstOutput.Should().Contain("Serializing Lemma FST");
            fstOutput.Should().Contain("Compressing Format v2 (.perodic)");
            fstOutput.Should().Contain("FST Compilation Complete");

            // 2. N-gram Reporter
            System.Console.SetOut(ngramWriter);
            var ngramReporter = new ConsoleProgressReporter();

            ngramReporter.Report(new NgramBuildProgress(NgramBuildPhase.CountingCorpus, 1, 2, 1024, 4096, 0, 0, 500, 0, 32 * 1024 * 1024));
            ngramReporter.Report(new NgramBuildProgress(NgramBuildPhase.SpillingChunk, 1, 2, 2048, 4096, 0, 0, 900, 1, 32 * 1024 * 1024));
            ngramReporter.Report(new NgramBuildProgress(NgramBuildPhase.MergingBigrams, 2, 2, 1024, 2048, 120, 0, 900, 1, 32 * 1024 * 1024));
            ngramReporter.Report(new NgramBuildProgress(NgramBuildPhase.MergingTrigrams, 2, 2, 1024, 2048, 80, 0, 900, 1, 32 * 1024 * 1024));
            ngramReporter.Report(new NgramBuildProgress(NgramBuildPhase.WritingBinary, 2, 2, 512, 1024, 200, 200, 900, 1, 32 * 1024 * 1024));
            ngramReporter.Report(new NgramBuildProgress(NgramBuildPhase.Completed, 2, 2, 4096, 4096, 200, 200, 900, 1, 32 * 1024 * 1024));
            ngramReporter.Complete();

            string ngramOutput = ngramWriter.ToString();
            ngramOutput.Should().Contain("[Phase 1/4] Counting Corpus N-grams");
            ngramOutput.Should().Contain("[Phase 2/4] Merging & Indexing Bigrams");
            ngramOutput.Should().Contain("[Phase 3/4] Merging & Indexing Trigrams");
            ngramOutput.Should().Contain("[Phase 4/4] Quantizing & Writing Format v2 (.perongram)");
            ngramOutput.Should().Contain("N-gram Model Build Complete");

            // 3. Test Generation Reporter
            System.Console.SetOut(testGenWriter);
            var testReporter = new ConsoleProgressReporter(ConsoleProgressReporter.CreateTestGenerationPhaseWeights());
            testReporter.Report(new TestGenerationProgress(TestGenerationPhase.HarvestingCorpus, 1, 25, 100, 20, 250, 1000, 40, 200, 48 * 1024 * 1024));
            testReporter.Report(new TestGenerationProgress(TestGenerationPhase.WritingOutput, 2, 100, 100, 85, 1000, 1000, 200, 200, 48 * 1024 * 1024));
            testReporter.Report(new TestGenerationProgress(TestGenerationPhase.Completed, 2, 100, 100, 85, 1000, 1000, 200, 200, 48 * 1024 * 1024));

            string testGenOutput = testGenWriter.ToString();
            testGenOutput.Should().Contain("[Phase 1/2] Harvesting Diverse Corpus Tests");
            testGenOutput.Should().Contain("[Phase 2/2] Serializing JSON Test Suites");
            testGenOutput.Should().Contain("Test Suite Generation Complete");
        }
        finally
        {
            System.Console.SetOut(originalOut);
        }
    }
}
