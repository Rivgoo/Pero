using Pero.Languages.Uk_UA.Tools.Console.Constants;
using Pero.Languages.Uk_UA.Tools.Console.Services;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class FileLocatorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));

    public FileLocatorTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void FileDiscoveryAndOutputPathHelpers_ResolveAndCreateExpectedDirectories()
    {
        ((Action)(() => _ = new FileLocator("  "))).Should().ThrowExactly<ArgumentException>();

        var locator = new FileLocator(_tempRoot);
        locator.BaseDirectory.Should().Be(Path.GetFullPath(_tempRoot));

        locator.FindCompiledDictionaries().Should().BeEmpty();
        locator.FindCompiledNgramModels().Should().BeEmpty();
        locator.FindCompiledAnagramIndices().Should().BeEmpty();
        locator.FindTextFiles().Should().BeEmpty();

        string rawDict = Path.Combine(_tempRoot, "vesum.txt");
        File.WriteAllText(rawDict, "слово");
        locator.FindTextFiles().Should().ContainSingle().Which.Should().Be(rawDict);

        string dictOut = locator.GetOutputPath("vesum.txt");
        string dictWithExt = locator.GetOutputPath("custom.perodic");
        string ngramDefault = locator.GetNgramOutputPath();
        string ngramCustom = locator.GetNgramOutputPath("custom_ngrams");
        string anagramDefault = locator.GetAnagramOutputPath();
        string generatedTests = locator.GetGeneratedTestsOutputPath();
        string cacheDir = locator.GetCacheDirectoryPath();

        Directory.Exists(locator.GetCompiledDirectoryPath()).Should().BeTrue();
        Directory.Exists(cacheDir).Should().BeTrue();

        Path.GetFileName(dictOut).Should().Be("vesum.perodic");
        Path.GetFileName(dictWithExt).Should().Be("custom.perodic");
        Path.GetFileName(ngramDefault).Should().Be(AppConstants.DefaultNgramFileName);
        Path.GetFileName(ngramCustom).Should().Be("custom_ngrams.perongram");
        Path.GetFileName(anagramDefault).Should().Be(AppConstants.DefaultAnagramFileName);
        Path.GetFileName(generatedTests).Should().Be(AppConstants.DefaultGeneratedTestsFileName);

        File.WriteAllBytes(dictOut, [1, 2, 3]);
        File.WriteAllBytes(ngramDefault, [4, 5, 6]);
        File.WriteAllBytes(anagramDefault, [7, 8, 9]);

        locator.FindCompiledDictionaries().Should().ContainSingle().Which.Should().Be(dictOut);
        locator.FindCompiledNgramModels().Should().ContainSingle().Which.Should().Be(ngramDefault);
        locator.FindCompiledAnagramIndices().Should().ContainSingle().Which.Should().Be(anagramDefault);

        ((Action)(() => locator.GetOutputPath(" "))).Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void TryResolveCorpusDirectory_DiscoversCorpusFolderInBaseDirectoryAutomatically()
    {
        var locator = new FileLocator(_tempRoot);
        locator.TryResolveCorpusDirectory().Should().BeNull();

        string corpusDir = Path.Combine(_tempRoot, "Corpus");
        Directory.CreateDirectory(corpusDir);

        // Even before files are added, fallback finds existing Corpus folder
        locator.TryResolveCorpusDirectory().Should().Be(Path.GetFullPath(corpusDir));

        // When populated with .txt files, resolves immediately
        File.WriteAllText(Path.Combine(corpusDir, "sample.txt"), "Сучасна українська мова розвивається.");
        locator.TryResolveCorpusDirectory().Should().Be(Path.GetFullPath(corpusDir));
    }

    [Fact]
    public void GetCorpusFilesAndComputeFingerprint_HandleNestedFilesAndMissingPaths()
    {
        string corpusRoot = Path.Combine(_tempRoot, "corpus");
        string nestedDir = Path.Combine(corpusRoot, "sub");
        Directory.CreateDirectory(nestedDir);

        string fileA = Path.Combine(corpusRoot, "a.txt");
        string fileB = Path.Combine(nestedDir, "b.txt");
        string ignoredMd = Path.Combine(corpusRoot, "readme.md");

        File.WriteAllText(fileA, "hello");
        File.WriteAllText(fileB, "world!!");
        File.WriteAllText(ignoredMd, "skip");

        var t1 = new DateTime(2025, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 2, 2, 15, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(fileA, t1);
        File.SetLastWriteTimeUtc(fileB, t2);

        var locator = new FileLocator(_tempRoot);
        locator.GetCorpusFiles("  ").Should().BeEmpty();
        locator.GetCorpusFiles(Path.Combine(_tempRoot, "missing")).Should().BeEmpty();

        IReadOnlyList<string> found = locator.GetCorpusFiles(corpusRoot);
        found.Should().BeEquivalentTo(fileA, fileB);

        CorpusFingerprint fp = FileLocator.ComputeCorpusFingerprint(
            corpusRoot,
            [fileA, fileB, Path.Combine(_tempRoot, "deleted.txt")]);

        fp.CorpusDirectory.Should().Be(Path.GetFullPath(corpusRoot));
        fp.FileCount.Should().Be(3);
        fp.TotalBytes.Should().Be(new FileInfo(fileA).Length + new FileInfo(fileB).Length);
        fp.LatestWriteUtc.Should().Be(t2);

        CorpusFingerprint emptyFp = FileLocator.ComputeCorpusFingerprint(" ", []);
        emptyFp.CorpusDirectory.Should().BeEmpty();
        emptyFp.TotalBytes.Should().Be(0L);
    }

    [Fact]
    public void TryResolveUkrainianResourcesAndTestsDirectories_FindRepositoryPaths()
    {
        var locator = new FileLocator(AppContext.BaseDirectory);
        string? resourcesDir = locator.TryResolveUkrainianResourcesDirectory();

        resourcesDir.Should().NotBeNull();
        File.Exists(Path.Combine(resourcesDir!, "segmentation.json")).Should().BeTrue();
        locator.TryResolveUkrainianSpellCheckTestsDirectory().Should().NotBeNull();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
