namespace Pero.Engine.Data.Caching;

/// <summary>
/// Immutable point-in-time snapshot of <see cref="BoundedLookupCache{TKey, TValue}"/> utilization and hit rate.
/// </summary>
public readonly record struct CacheStatistics(
    long Hits,
    long Misses,
    int CurrentGenerationCount,
    int PreviousGenerationCount,
    int MaxEntriesPerGeneration)
{
    public int TotalCount => CurrentGenerationCount + PreviousGenerationCount;

    public double HitRatio => Hits + Misses == 0
        ? 0d
        : (double)Hits / (Hits + Misses);
}
