namespace Pero.Tools.Compiler.Models;

public enum FstBuildPhase
{
    ParsingEntries = 0,
    BuildingParadigms = 1,
    BuildingForwardDawg = 2,
    SerializingForwardFst = 3,
    BuildingLemmaDawg = 4,
    SerializingLemmaFst = 5,
    CompressingBinary = 6,
    Completed = 7
}

public readonly record struct FstBuildProgress(
    FstBuildPhase Phase,
    long ProcessedUnits,
    long TotalUnits,
    long CurrentMemoryBytes = 0);
