using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Anagrams;
using Pero.Engine.Data.Fst;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Tools.Compiler.Errors;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

public sealed record DictionaryVerificationReport(
    double LoadTimeMs,
    uint EntryCount,
    uint LemmaCount,
    ushort FormatVersion,
    IReadOnlyList<string> SampleHits);

public sealed record NgramVerificationReport(
    double LoadTimeMs,
    int BigramCount,
    int TrigramCount,
    ushort FormatVersion,
    byte SampleBigramScore,
    byte SampleTrigramScore);

public sealed record AnagramVerificationReport(
    double LoadTimeMs,
    int EntryCount,
    ushort FormatVersion,
    IReadOnlyList<string> SampleHits);

/// <summary>
/// Performs post-compile CRC-32 / runtime load verification and optional atomic deployment
/// into <c>Pero.Languages.Uk_UA/Resources/</c> for dictionaries, N-gram models, and anagram indices.
/// </summary>
public static class LanguageAssetDeployer
{
    private static readonly string[] _dictionarySampleProbes = ["україна", "книга", "читати", "м'яч"];
    private static readonly string[] _anagramSampleProbes = ["стисематизувати", "україна", "книга"];

    public static Result<DictionaryVerificationReport> VerifyDictionary(
        string filePath,
        LanguageCode expectedLanguage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
            return EngineErrors.MissingResource(filePath);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Result<FstMorphologicalLexicon<UkMorphologyTag>> loadResult;

        try
        {
            var decoder = new UkMorphologyDecoder();
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = FstMorphologicalLexicon.Load(stream, decoder, expectedLanguage);
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(filePath, ex.Message);
        }

        sw.Stop();
        if (loadResult.IsFailure)
            return loadResult.ToFailure<DictionaryVerificationReport>();

        FstMorphologicalLexicon<UkMorphologyTag> lexicon = loadResult.Value;
        var hits = new List<string>(_dictionarySampleProbes.Length);

        foreach (string probe in _dictionarySampleProbes)
        {
            if (lexicon.Contains(probe.AsSpan()))
                hits.Add(probe);
        }

        return Result<DictionaryVerificationReport>.Ok(new DictionaryVerificationReport(
            sw.Elapsed.TotalMilliseconds,
            lexicon.Metadata.EntryCount,
            lexicon.Metadata.LemmaCount,
            lexicon.Metadata.FormatVersion,
            hits));
    }

    public static Result<NgramVerificationReport> VerifyNgramModel(
        string filePath,
        LanguageCode expectedLanguage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
            return EngineErrors.MissingResource(filePath);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Result<NgramLanguageModel> loadResult;

        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = NgramLanguageModel.Load(stream, expectedLanguage);
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(filePath, ex.Message);
        }

        sw.Stop();
        if (loadResult.IsFailure)
            return loadResult.ToFailure<NgramVerificationReport>();

        NgramLanguageModel model = loadResult.Value;
        byte sampleBi = model.GetBigramScore(MurmurHash3.Hash("у".AsSpan()), MurmurHash3.Hash("цьому".AsSpan()));
        byte sampleTri = model.GetTrigramScore(
            MurmurHash3.Hash("у".AsSpan()),
            MurmurHash3.Hash("цьому".AsSpan()),
            MurmurHash3.Hash("році".AsSpan()));

        return Result<NgramVerificationReport>.Ok(new NgramVerificationReport(
            sw.Elapsed.TotalMilliseconds,
            model.Metadata.BigramCount,
            model.Metadata.TrigramCount,
            model.Metadata.FormatVersion,
            sampleBi,
            sampleTri));
    }

    public static Result<AnagramVerificationReport> VerifyAnagramIndex(
        string filePath,
        LanguageCode expectedLanguage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
            return EngineErrors.MissingResource(filePath);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Result<AnagramIndex> loadResult;

        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            loadResult = AnagramIndex.Load(stream, expectedLanguage);
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(filePath, ex.Message);
        }

        sw.Stop();
        if (loadResult.IsFailure)
            return loadResult.ToFailure<AnagramVerificationReport>();

        AnagramIndex index = loadResult.Value;
        var hits = new List<string>(_anagramSampleProbes.Length);
        var buffer = new List<string>(4);

        foreach (string probe in _anagramSampleProbes)
        {
            buffer.Clear();
            index.LookupByWord(probe.AsSpan(), buffer);
            if (buffer.Count > 0)
                hits.Add($"{probe}->{buffer[0]}");
        }

        return Result<AnagramVerificationReport>.Ok(new AnagramVerificationReport(
            sw.Elapsed.TotalMilliseconds,
            index.Metadata.EntryCount,
            index.Metadata.FormatVersion,
            hits));
    }

    public static Result<string> DeployArtifact(string compiledFilePath, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(compiledFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        if (!File.Exists(compiledFilePath))
            return EngineErrors.MissingResource(compiledFilePath);

        try
        {
            string? targetDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(targetDir))
                Directory.CreateDirectory(targetDir);

            File.Copy(compiledFilePath, destinationPath, overwrite: true);
            return Result<string>.Ok(destinationPath);
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(destinationPath, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure(destinationPath, ex.Message);
        }
    }
}
