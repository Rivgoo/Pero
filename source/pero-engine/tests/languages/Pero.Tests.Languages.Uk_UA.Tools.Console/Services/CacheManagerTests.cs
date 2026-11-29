using Pero.Core.Common.Errors;
using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Serialization;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class CacheManagerTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));

    public CacheManagerTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void Constructor_CreatesCacheDirectory_AndValidatesArguments()
    {
        ((Action)(() => _ = new CacheManager("   "))).Should().ThrowExactly<ArgumentException>();

        var manager = new CacheManager(_tempRoot);
        Directory.Exists(Path.Combine(_tempRoot, AppConstants.CacheDirectoryName)).Should().BeTrue();

        ((Action)(() => manager.Save(" ", new FrequencyCachePayload(), ConsoleJsonContext.Default.FrequencyCachePayload)))
            .Should().ThrowExactly<ArgumentException>();
        ((Action)(() => manager.Save("k", new FrequencyCachePayload(), null!)))
            .Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => manager.Load(" ", ConsoleJsonContext.Default.FrequencyCachePayload)))
            .Should().ThrowExactly<ArgumentException>();
        ((Action)(() => manager.Exists(" "))).Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void SaveLoadAndExists_RoundTripFrequencyCachePayloadCleanly()
    {
        var manager = new CacheManager(_tempRoot);
        manager.Exists("frequencies").Should().BeFalse();

        var timestamp = new DateTime(2026, 5, 1, 12, 30, 0, DateTimeKind.Utc);
        var payload = new FrequencyCachePayload
        {
            CorpusDirectory = "D:/corpus",
            FileCount = 42,
            TotalBytes = 1_234_567L,
            LatestWriteUtc = timestamp,
            SourceDictionaryFile = "vesum.txt",
            FilteredByDictionary = true,
            LowercaseEntries = true,
            NormalizeApostrophes = true,
            CreatedUtc = timestamp,
            Frequencies = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
            {
                ["україна"] = 31,
                ["книга"] = 24
            }
        };

        manager.Save("frequencies", payload, ConsoleJsonContext.Default.FrequencyCachePayload).AssertSuccess();
        manager.Exists("frequencies").Should().BeTrue();

        FrequencyCachePayload loaded = manager.Load("frequencies", ConsoleJsonContext.Default.FrequencyCachePayload).AssertSuccess();
        loaded.CorpusDirectory.Should().Be("D:/corpus");
        loaded.FileCount.Should().Be(42);
        loaded.TotalBytes.Should().Be(1_234_567L);
        loaded.LatestWriteUtc.Should().Be(timestamp);
        loaded.SourceDictionaryFile.Should().Be("vesum.txt");
        loaded.FilteredByDictionary.Should().BeTrue();
        loaded.Frequencies["україна"].Should().Be(31);
        loaded.Frequencies["книга"].Should().Be(24);
    }

    [Fact]
    public void Load_WhenMissingCorruptedOrNullPayload_ReturnsExpectedErrors()
    {
        var manager = new CacheManager(_tempRoot);

        manager.Load("missing_key", ConsoleJsonContext.Default.FrequencyCachePayload)
            .AssertFailure(ErrorType.NotFound, "Cache.NotFound");

        string cacheDir = Path.Combine(_tempRoot, AppConstants.CacheDirectoryName);
        File.WriteAllText(Path.Combine(cacheDir, "corrupt.json"), "{ invalid json");
        manager.Load("corrupt", ConsoleJsonContext.Default.FrequencyCachePayload)
            .AssertFailure(ErrorType.Format, "Cache.CorruptedJson");

        File.WriteAllText(Path.Combine(cacheDir, "null_payload.json"), "null");
        manager.Load("null_payload", ConsoleJsonContext.Default.FrequencyCachePayload)
            .AssertFailure(ErrorType.Format, "Cache.NullPayload");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
