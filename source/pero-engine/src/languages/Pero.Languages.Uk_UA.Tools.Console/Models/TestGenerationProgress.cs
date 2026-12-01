namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public enum TestGenerationPhase
{
    HarvestingCorpus = 0,
    WritingOutput = 1,
    Completed = 2
}

public readonly record struct TestGenerationProgress(
    TestGenerationPhase Phase,
    int PassNumber,
    int VisitedFilesCount,
    int TotalCorpusFilesCount,
    int ContributingFilesCount,
    int GeneratedCases,
    int TargetCases,
    int GeneratedNegatives,
    int TargetNegatives,
    long CurrentMemoryBytes);
