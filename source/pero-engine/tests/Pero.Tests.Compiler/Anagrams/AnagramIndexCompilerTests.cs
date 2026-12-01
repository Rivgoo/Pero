using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Identity;
using Pero.Engine.Data.Anagrams;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Anagrams;

public sealed class AnagramIndexCompilerTests
{
    [Fact]
    public async Task CompileThenLoadSyncAndAsync_RecoversAnagramsDeduplicatesAndEnforcesMaxEntries()
    {
        var compiler = new AnagramIndexCompiler();
        var options = new AnagramBuildOptions(
            LanguageCode.UkUa,
            minWordLength: 5,
            maxWordLength: 24,
            maxEntries: 5,
            normalizationCulture: CultureInfo.GetCultureInfo("uk-UA"));

        (string Word, byte Frequency)[] input =
        [
            ("кіт", 31),                    // Too short (< 5) -> skipped
            ("СИСТЕМАТИЗУВАТИ", 25),
            ("систематизувати", 20),        // Duplicate -> keeps max freq 25
            ("лабораторія", 22),
            ("місто", 28),
            ("мості", 18),                  // Shares exact multiset with "місто"
            ("програма", 24),
            ("рідкіснеслівце", 1)           // Cut off by maxEntries=5
        ];

        using var compiled = new MemoryStream();
        AnagramBuildStatistics stats = compiler.Compile(input, compiled, options).AssertSuccess();

        stats.EntryCount.Should().Be(5);
        stats.UniqueSignatureCount.Should().Be(4, "'місто' and 'мості' share one multiset signature");
        stats.PayloadCrc32.Should().NotBe(0u);

        byte[] binary = compiled.ToArray();

        using var syncRead = new MemoryStream(binary);
        AnagramIndex syncIndex = AnagramIndex.Load(syncRead, LanguageCode.UkUa).AssertSuccess();

        using var asyncRead = new MemoryStream(binary);
        AnagramIndex asyncIndex = (await AnagramIndex.LoadAsync(asyncRead, LanguageCode.UkUa)).AssertSuccess();

        foreach (AnagramIndex index in new[] { syncIndex, asyncIndex })
        {
            index.Metadata.EntryCount.Should().Be(5);
            index.Metadata.FormatVersion.Should().Be(1);

            var hits = new List<string>();
            index.LookupByWord("стисематизувати".AsSpan(), hits);
            hits.Should().ContainSingle().Which.Should().Be("систематизувати");

            hits.Clear();
            index.LookupByWord("істом".AsSpan(), hits);
            hits.Should().BeEquivalentTo("місто", "мості");

            hits.Clear();
            index.LookupByWord("рідкіснеслівце".AsSpan(), hits);
            hits.Should().BeEmpty("lowest-frequency entry exceeded MaxEntries cap");
        }
    }

    [Fact]
    public void Compile_ValidatesOptionsNonWritableStreamAndCancellation()
    {
        var compiler = new AnagramIndexCompiler();

        using (var ms = new MemoryStream())
        {
            compiler.Compile([], ms, new AnagramBuildOptions(default))
                .AssertValidationFailure(nameof(AnagramBuildOptions.Language));

            compiler.Compile([], ms, new AnagramBuildOptions(LanguageCode.UkUa, minWordLength: 1))
                .AssertValidationFailure(nameof(AnagramBuildOptions.MinWordLength));

            compiler.Compile([], ms, new AnagramBuildOptions(LanguageCode.UkUa, maxEntries: 0))
                .AssertValidationFailure(nameof(AnagramBuildOptions.MaxEntries));
        }

        using (var nonWritable = new NonWritableStream())
        {
            compiler.Compile([("книга", 20)], nonWritable, new AnagramBuildOptions(LanguageCode.UkUa))
                .AssertFailure(ErrorType.Validation, "Compiler.NonWritableStream");
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using (var ms = new MemoryStream())
        {
            compiler.Compile([("книга", 20)], ms, new AnagramBuildOptions(LanguageCode.UkUa), cts.Token)
                .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
        }
    }
}
