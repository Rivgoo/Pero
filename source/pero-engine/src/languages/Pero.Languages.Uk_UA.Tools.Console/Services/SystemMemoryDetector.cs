namespace Pero.Languages.Uk_UA.Tools.Console.Services;

public readonly record struct SystemMemoryProfile(
    long TotalAvailableBytes,
    int RecommendedSpillBudgetMb,
    int ProcessorCount);

public static class SystemMemoryDetector
{
    private const long FallbackAvailableBytes = 4L * 1024 * 1024 * 1024;
    private const int MinBudgetMb = 512;
    private const int MaxBudget64BitMb = 4_096;
    private const int MaxBudget32BitMb = 768;

    public static SystemMemoryProfile Detect()
    {
        GCMemoryInfo info = GC.GetGCMemoryInfo();
        long available = info.TotalAvailableMemoryBytes > 0
            ? info.TotalAvailableMemoryBytes
            : FallbackAvailableBytes;

        int maxMb = Environment.Is64BitProcess ? MaxBudget64BitMb : MaxBudget32BitMb;
        int recommendedMb = (int)Math.Clamp((available * 0.40d) / (1024d * 1024d), MinBudgetMb, maxMb);

        return new SystemMemoryProfile(available, recommendedMb, Environment.ProcessorCount);
    }
}
