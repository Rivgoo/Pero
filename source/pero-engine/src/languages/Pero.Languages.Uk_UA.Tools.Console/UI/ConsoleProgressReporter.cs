using System.Globalization;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Tools.Compiler.Models;

namespace Pero.Languages.Uk_UA.Tools.Console.UI;

/// <summary>
/// Unified progress reporter bridging corpus frequency counting, FST compilation, N-gram generation,
/// and multi-file test/benchmark generation into <see cref="ConsoleProgressRenderer"/> and <see cref="EtaEstimator"/>.
/// </summary>
public sealed class ConsoleProgressReporter :
    IProgress<NgramBuildProgress>,
    IProgress<FstBuildProgress>,
    IProgress<CorpusProgress>,
    IProgress<TestGenerationProgress>
{
    private readonly ConsoleProgressRenderer _renderer = new();
    private readonly EtaEstimator _etaEstimator;
    private readonly bool _hasCorpusFrequencyStep;

    public ConsoleProgressReporter(IReadOnlyDictionary<string, double> phaseWeights, bool hasCorpusFrequencyStep = false)
    {
        ArgumentNullException.ThrowIfNull(phaseWeights);
        _etaEstimator = new EtaEstimator(phaseWeights);
        _hasCorpusFrequencyStep = hasCorpusFrequencyStep;
    }

    public ConsoleProgressReporter()
        : this(CreateNgramPhaseWeights())
    {
    }

    public static IReadOnlyDictionary<string, double> CreateNgramPhaseWeights() =>
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            [nameof(NgramBuildPhase.CountingCorpus)] = 0.55d,
            [nameof(NgramBuildPhase.MergingBigrams)] = 0.15d,
            [nameof(NgramBuildPhase.MergingTrigrams)] = 0.20d,
            [nameof(NgramBuildPhase.WritingBinary)] = 0.10d
        };

    public static IReadOnlyDictionary<string, double> CreateFstPhaseWeights(bool includeCorpusFrequencies)
    {
        if (includeCorpusFrequencies)
        {
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["CorpusFreq"] = 0.32d,
                [nameof(FstBuildPhase.ParsingEntries)] = 0.20d,
                [nameof(FstBuildPhase.BuildingParadigms)] = 0.05d,
                [nameof(FstBuildPhase.BuildingForwardDawg)] = 0.20d,
                [nameof(FstBuildPhase.SerializingForwardFst)] = 0.08d,
                [nameof(FstBuildPhase.BuildingLemmaDawg)] = 0.06d,
                [nameof(FstBuildPhase.SerializingLemmaFst)] = 0.03d,
                [nameof(FstBuildPhase.CompressingBinary)] = 0.06d
            };
        }

        return new Dictionary<string, double>(StringComparer.Ordinal)
        {
            [nameof(FstBuildPhase.ParsingEntries)] = 0.28d,
            [nameof(FstBuildPhase.BuildingParadigms)] = 0.07d,
            [nameof(FstBuildPhase.BuildingForwardDawg)] = 0.30d,
            [nameof(FstBuildPhase.SerializingForwardFst)] = 0.12d,
            [nameof(FstBuildPhase.BuildingLemmaDawg)] = 0.09d,
            [nameof(FstBuildPhase.SerializingLemmaFst)] = 0.05d,
            [nameof(FstBuildPhase.CompressingBinary)] = 0.09d
        };
    }

    public static IReadOnlyDictionary<string, double> CreateTestGenerationPhaseWeights() =>
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            [nameof(TestGenerationPhase.HarvestingCorpus)] = 0.96d,
            [nameof(TestGenerationPhase.WritingOutput)] = 0.04d
        };

    public void Report(CorpusProgress value)
    {
        EtaEstimate eta = _etaEstimator.Update("CorpusFreq", value.ProcessedBytes, value.TotalBytes);

        string header = $"[Phase 1/8] Counting Corpus Frequencies ({value.ProcessedFiles:N0}/{value.TotalFiles:N0} files)";
        string units = $"{ConsoleProgressRenderer.FormatBytes(value.ProcessedBytes)} / {ConsoleProgressRenderer.FormatBytes(value.TotalBytes)}";
        string speed = eta.ThroughputUnitsPerSecond > 0d
            ? $"{ConsoleProgressRenderer.FormatBytes((long)eta.ThroughputUnitsPerSecond)}/s"
            : "0 B/s";

        string metrics = $"{speed}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}";
        bool force = value.TotalBytes > 0 && value.ProcessedBytes >= value.TotalBytes;
        _renderer.Render(header, units, metrics, eta, force);
    }

    public void Report(FstBuildProgress value)
    {
        if (value.Phase == FstBuildPhase.Completed)
        {
            EtaEstimate finalEta = _etaEstimator.Update(nameof(FstBuildPhase.CompressingBinary), 1, 1);
            _renderer.Render(
                "FST Compilation Complete",
                "100%",
                $"RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}",
                finalEta,
                force: true);
            _renderer.Complete();
            return;
        }

        string phaseKey = value.Phase.ToString();
        EtaEstimate eta = _etaEstimator.Update(phaseKey, value.ProcessedUnits, value.TotalUnits);

        int offset = _hasCorpusFrequencyStep ? 1 : 0;
        int totalSteps = 7 + offset;
        int stepNumber = (int)value.Phase + 1 + offset;
        bool isBytePhase = value.Phase is FstBuildPhase.ParsingEntries or FstBuildPhase.CompressingBinary;

        string header = value.Phase switch
        {
            FstBuildPhase.ParsingEntries => $"[Phase {stepNumber}/{totalSteps}] Parsing Dictionary & Rules",
            FstBuildPhase.BuildingParadigms => $"[Phase {stepNumber}/{totalSteps}] Deduplicating Paradigms",
            FstBuildPhase.BuildingForwardDawg => $"[Phase {stepNumber}/{totalSteps}] Building Forward DAWG",
            FstBuildPhase.SerializingForwardFst => $"[Phase {stepNumber}/{totalSteps}] Serializing Forward FST",
            FstBuildPhase.BuildingLemmaDawg => $"[Phase {stepNumber}/{totalSteps}] Building Lemma DAWG",
            FstBuildPhase.SerializingLemmaFst => $"[Phase {stepNumber}/{totalSteps}] Serializing Lemma FST",
            FstBuildPhase.CompressingBinary => $"[Phase {stepNumber}/{totalSteps}] Compressing Format v2 (.perodic)",
            _ => value.Phase.ToString()
        };

        string units = isBytePhase
            ? $"{ConsoleProgressRenderer.FormatBytes(value.ProcessedUnits)} / {ConsoleProgressRenderer.FormatBytes(value.TotalUnits)}"
            : $"{value.ProcessedUnits:N0} / {value.TotalUnits:N0}";

        string speed = eta.ThroughputUnitsPerSecond > 0d
            ? (isBytePhase
                ? $"{ConsoleProgressRenderer.FormatBytes((long)eta.ThroughputUnitsPerSecond)}/s"
                : string.Create(CultureInfo.InvariantCulture, $"{eta.ThroughputUnitsPerSecond:N0} items/s"))
            : "0/s";

        string metrics = $"{speed}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}";
        _renderer.Render(header, units, metrics, eta, force: false);
    }

    public void Report(NgramBuildProgress value)
    {
        if (value.Phase == NgramBuildPhase.Completed)
        {
            EtaEstimate finalEta = _etaEstimator.Update(nameof(NgramBuildPhase.WritingBinary), 1, 1);
            _renderer.Render(
                "N-gram Model Build Complete",
                $"{value.TotalFiles:N0}/{value.TotalFiles:N0} files",
                $"Tokens: {value.ValidTokensProcessed:N0}  |  Spills: {value.SpilledChunks:N0}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}",
                finalEta,
                force: true);
            _renderer.Complete();
            return;
        }

        NgramBuildPhase effectivePhase = value.Phase == NgramBuildPhase.SpillingChunk
            ? NgramBuildPhase.CountingCorpus
            : value.Phase;

        string phaseKey = effectivePhase.ToString();
        EtaEstimate eta = _etaEstimator.Update(phaseKey, value.ProcessedBytes, value.TotalBytes);

        string header = effectivePhase switch
        {
            NgramBuildPhase.CountingCorpus => $"[Phase 1/4] Counting Corpus N-grams ({value.ProcessedFiles:N0}/{value.TotalFiles:N0} files)",
            NgramBuildPhase.MergingBigrams => "[Phase 2/4] Merging & Indexing Bigrams",
            NgramBuildPhase.MergingTrigrams => "[Phase 3/4] Merging & Indexing Trigrams",
            NgramBuildPhase.WritingBinary => "[Phase 4/4] Quantizing & Writing Format v2 (.perongram)",
            _ => value.Phase.ToString()
        };

        string units = value.TotalBytes > 0
            ? $"{ConsoleProgressRenderer.FormatBytes(value.ProcessedBytes)} / {ConsoleProgressRenderer.FormatBytes(value.TotalBytes)}"
            : $"{value.ProcessedFiles:N0} / {value.TotalFiles:N0} files";

        string speed = eta.ThroughputUnitsPerSecond > 0d
            ? $"{ConsoleProgressRenderer.FormatBytes((long)eta.ThroughputUnitsPerSecond)}/s"
            : "0 B/s";

        string extra = effectivePhase == NgramBuildPhase.CountingCorpus
            ? $"Tokens: {value.ValidTokensProcessed:N0}  |  Spills: {value.SpilledChunks:N0}"
            : $"Entries: {value.ProcessedItems:N0}";

        string metrics = $"{speed}  |  {extra}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}";
        _renderer.Render(header, units, metrics, eta, force: false);
    }

    public void Report(TestGenerationProgress value)
    {
        if (value.Phase == TestGenerationPhase.Completed)
        {
            EtaEstimate finalEta = _etaEstimator.Update(nameof(TestGenerationPhase.WritingOutput), 1, 1);
            string summaryMetrics = value.TargetNegatives > 0
                ? $"Cases: {value.GeneratedCases:N0}  |  Neg: {value.GeneratedNegatives:N0}  |  Distinct Files: {value.ContributingFilesCount:N0}/{value.TotalCorpusFilesCount:N0}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}"
                : $"Cases: {value.GeneratedCases:N0}  |  Distinct Files: {value.ContributingFilesCount:N0}/{value.TotalCorpusFilesCount:N0}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}";

            _renderer.Render(
                "Test Suite Generation Complete",
                "100%",
                summaryMetrics,
                finalEta,
                force: true);
            _renderer.Complete();
            return;
        }

        if (value.Phase == TestGenerationPhase.WritingOutput)
        {
            EtaEstimate writeEta = _etaEstimator.Update(nameof(TestGenerationPhase.WritingOutput), 1, 2);
            _renderer.Render(
                "[Phase 2/2] Serializing JSON Test Suites",
                $"{value.GeneratedCases + value.GeneratedNegatives:N0} items",
                $"Distinct Files: {value.ContributingFilesCount:N0}/{value.TotalCorpusFilesCount:N0}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}",
                writeEta,
                force: true);
            return;
        }

        long totalTargets = Math.Max(1L, (long)value.TargetCases + value.TargetNegatives);
        long processed = Math.Min(totalTargets, (long)value.GeneratedCases + value.GeneratedNegatives);
        EtaEstimate eta = _etaEstimator.Update(nameof(TestGenerationPhase.HarvestingCorpus), processed, totalTargets);

        string header = string.Create(
            CultureInfo.InvariantCulture,
            $"[Phase 1/2] Harvesting Diverse Corpus Tests (Pass {value.PassNumber} | Visited {value.VisitedFilesCount:N0}/{value.TotalCorpusFilesCount:N0} files)");

        string units = string.Create(
            CultureInfo.InvariantCulture,
            $"{processed:N0} / {totalTargets:N0} items");

        string speed = eta.ThroughputUnitsPerSecond > 0d
            ? string.Create(CultureInfo.InvariantCulture, $"{eta.ThroughputUnitsPerSecond:N0} items/s")
            : "0 items/s";

        string metrics = value.TargetNegatives > 0
            ? $"{speed}  |  Bench: {value.GeneratedCases:N0}/{value.TargetCases:N0}  |  Neg: {value.GeneratedNegatives:N0}/{value.TargetNegatives:N0}  |  Unique Files: {value.ContributingFilesCount:N0}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}"
            : $"{speed}  |  Unique Files: {value.ContributingFilesCount:N0}/{value.TotalCorpusFilesCount:N0}  |  RAM: {ConsoleProgressRenderer.FormatBytes(value.CurrentMemoryBytes)}";

        bool force = processed >= totalTargets;
        _renderer.Render(header, units, metrics, eta, force);
    }

    public void Complete() =>
        _renderer.Complete();
}
