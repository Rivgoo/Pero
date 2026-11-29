using Pero.Engine.Data.Caching;

namespace Pero.Tests.Engine.Data;

public sealed class BoundedLookupCacheTests
{
    [Fact]
    public void Constructor_NonPositiveCapacity_ThrowsArgumentOutOfRangeException()
    {
        ((Action)(() => _ = new BoundedLookupCache<string, int>(0)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("maxEntriesPerGeneration");

        ((Action)(() => _ = new BoundedLookupCache<string, int>(-5)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("maxEntriesPerGeneration");
    }

    [Fact]
    public void SetAndTryGetValue_EnforcesCapacityCapAndPromotesHotKeysAcrossRotations()
    {
        var cache = new BoundedLookupCache<int, string>(maxEntriesPerGeneration: 3);

        cache.Set(1, "one");
        cache.Set(2, "two");
        cache.Set(3, "three");
        cache.CreateStatistics().TotalCount.Should().Be(3);

        // Inserting key 4 triggers rotation: _previous={1,2,3}, _current={4}
        cache.Set(4, "four");
        cache.CreateStatistics().CurrentGenerationCount.Should().Be(1);
        cache.CreateStatistics().PreviousGenerationCount.Should().Be(3);

        // Accessing key 1 promotes it into _current so it survives next rotation
        cache.TryGetValue(1, out string? promoted).Should().BeTrue();
        promoted.Should().Be("one");

        cache.Set(5, "five");
        cache.Set(6, "six"); // Triggers second rotation: {1,4,5} become _previous, key 2 and 3 evicted!

        cache.TryGetValue(1, out _).Should().BeTrue();
        cache.TryGetValue(2, out _).Should().BeFalse();
        cache.TryGetValue(3, out _).Should().BeFalse();
        cache.CreateStatistics().TotalCount.Should().BeLessThanOrEqualTo(6);
    }

    [Fact]
    public void GetOrAdd_ClearAndStatistics_TrackHitsMissesAndResetCleanly()
    {
        var cache = new BoundedLookupCache<string, int>(maxEntriesPerGeneration: 4, StringComparer.Ordinal);
        cache.CreateStatistics().HitRatio.Should().Be(0d);

        int factoryCalls = 0;
        int v1 = cache.GetOrAdd("alpha", _ => ++factoryCalls);
        int v2 = cache.GetOrAdd("alpha", _ => ++factoryCalls);

        v1.Should().Be(1);
        v2.Should().Be(1);
        factoryCalls.Should().Be(1);

        CacheStatistics stats = cache.CreateStatistics();
        stats.Misses.Should().Be(1);
        stats.Hits.Should().Be(1);
        stats.HitRatio.Should().Be(0.5d);

        cache.Clear();
        CacheStatistics cleared = cache.CreateStatistics();
        cleared.TotalCount.Should().Be(0);
        cleared.Hits.Should().Be(0);
        cleared.Misses.Should().Be(0);
    }

    [Fact]
    public void Cache_UnderEightThreadConcurrentStress_StaysWithinStrictMemoryBound()
    {
        const int capPerGen = 64;
        var cache = new BoundedLookupCache<int, int>(capPerGen);

        Parallel.For(0, 8, worker =>
        {
            for (int i = 0; i < 1_000; i++)
            {
                int key = (worker * 500) + i;
                cache.GetOrAdd(key, static k => k * 2);
                cache.TryGetValue(key % 50, out _);
            }
        });

        cache.CreateStatistics().TotalCount.Should().BeLessThanOrEqualTo(capPerGen * 2);
    }
}
