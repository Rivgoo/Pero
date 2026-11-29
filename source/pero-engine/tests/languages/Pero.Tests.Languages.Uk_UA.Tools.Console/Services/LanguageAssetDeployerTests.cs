using Pero.Core.Common.Errors;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class LanguageAssetDeployerTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));

    public LanguageAssetDeployerTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void VerifyDictionary_ValidatesFormatV2UkDictionaryAndCatchesMissingOrCorruptFiles()
    {
        string dictPath = Path.Combine(_tempRoot, "uk_UA.perodic");
        CompileSampleUkrainianDictionary(dictPath);

        DictionaryVerificationReport report = LanguageAssetDeployer.VerifyDictionary(dictPath, LanguageCode.UkUa).AssertSuccess();
        report.FormatVersion.Should().Be(2);
        report.EntryCount.Should().Be(4u);
        report.LemmaCount.Should().Be(4u);
        report.LoadTimeMs.Should().BeGreaterThanOrEqualTo(0d);
        report.SampleHits.Should().BeEquivalentTo("україна", "книга", "читати", "м'яч");

        LanguageAssetDeployer.VerifyDictionary(dictPath, LanguageCode.EnUs)
            .AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        LanguageAssetDeployer.VerifyDictionary(Path.Combine(_tempRoot, "missing.perodic"), LanguageCode.UkUa)
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        string corruptPath = Path.Combine(_tempRoot, "corrupt.perodic");
        File.WriteAllBytes(corruptPath, [0x01, 0x02, 0x03]);
        LanguageAssetDeployer.VerifyDictionary(corruptPath, LanguageCode.UkUa)
            .AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        ((Action)(() => _ = LanguageAssetDeployer.VerifyDictionary("  ", LanguageCode.UkUa)))
            .Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void VerifyNgramModel_ValidatesFormatV2ModelAndSampleProbesAndCatchesMissingOrCorruptFiles()
    {
        string ngramPath = Path.Combine(_tempRoot, "uk_UA.perongram");
        byte[] validBytes = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("у", "цьому", 175)
            .AddTrigram("у", "цьому", "році", 220)
            .BuildCompressedBytes();

        File.WriteAllBytes(ngramPath, validBytes);

        NgramVerificationReport report = LanguageAssetDeployer.VerifyNgramModel(ngramPath, LanguageCode.UkUa).AssertSuccess();
        report.FormatVersion.Should().Be(2);
        report.BigramCount.Should().Be(1);
        report.TrigramCount.Should().Be(1);
        report.SampleBigramScore.Should().Be(175);
        report.SampleTrigramScore.Should().Be(220);

        LanguageAssetDeployer.VerifyNgramModel(ngramPath, LanguageCode.EnUs)
            .AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        LanguageAssetDeployer.VerifyNgramModel(Path.Combine(_tempRoot, "missing.perongram"), LanguageCode.UkUa)
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        string corruptPath = Path.Combine(_tempRoot, "corrupt.perongram");
        File.WriteAllBytes(corruptPath, [0x10, 0x20, 0x30]);
        LanguageAssetDeployer.VerifyNgramModel(corruptPath, LanguageCode.UkUa)
            .AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        ((Action)(() => _ = LanguageAssetDeployer.VerifyNgramModel(" ", LanguageCode.UkUa)))
            .Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void DeployArtifact_CreatesDestinationDirectoryCopiesAndOverwritesAtomically()
    {
        string sourcePath = Path.Combine(_tempRoot, "src_artifact.bin");
        string destPath = Path.Combine(_tempRoot, "nested", "Resources", "dest_artifact.bin");
        File.WriteAllBytes(sourcePath, [1, 2, 3, 4]);

        string deployed = LanguageAssetDeployer.DeployArtifact(sourcePath, destPath).AssertSuccess();
        deployed.Should().Be(destPath);
        File.ReadAllBytes(destPath).Should().Equal(1, 2, 3, 4);

        // Overwrite existing target
        File.WriteAllBytes(sourcePath, [9, 8, 7]);
        LanguageAssetDeployer.DeployArtifact(sourcePath, destPath).AssertSuccess();
        File.ReadAllBytes(destPath).Should().Equal(9, 8, 7);

        LanguageAssetDeployer.DeployArtifact(Path.Combine(_tempRoot, "missing.bin"), destPath)
            .AssertFailure(ErrorType.ResourceUnavailable, "Resource.Missing");

        ((Action)(() => _ = LanguageAssetDeployer.DeployArtifact(" ", destPath))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => _ = LanguageAssetDeployer.DeployArtifact(sourcePath, " "))).Should().ThrowExactly<ArgumentException>();
    }

    private static void CompileSampleUkrainianDictionary(string outputPath)
    {
        var plugin = new UkMorphologyCompilerPlugin();
        var facade = new FstSuffixDictionaryCompilerFacade(
            new FstSuffixDictionaryParser(plugin),
            new FstSerializer());

        string[] lines =
        [
            "україна україна noun:v_naz:f:s",
            "книга книга noun:v_naz:f:s",
            "читати читати verb:imperf:inf",
            "м'яч м'яч noun:v_naz:m:s"
        ];

        using FileStream outStream = File.Create(outputPath);
        facade.Compile(lines, outStream, new FstBuildOptions(LanguageCode.UkUa)).AssertSuccess();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
