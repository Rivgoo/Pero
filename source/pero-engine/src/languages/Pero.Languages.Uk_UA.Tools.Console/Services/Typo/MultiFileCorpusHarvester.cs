using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Lexicon;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;
using Pero.Tools.Compiler.Errors;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed record StratifiedHarvestSummary(
    GeneratedTypoBenchmarkSuite BenchmarkSuite,
    GeneratedNegativeImmunitySuite NegativeSuite,
    int TotalCorpusFiles,
    int DistinctContributingFiles,
    IReadOnlyDictionary<string, int> DomainCounts,
    TimeSpan Elapsed);

public sealed record LegacyHarvestSummary(
    SpellingTestSuite Suite,
    int TotalCorpusFiles,
    int DistinctContributingFiles,
    IReadOnlyDictionary<string, int> CategoryCounts,
    TimeSpan Elapsed);

/// <summary>
/// Round-robin multi-file corpus harvester guaranteeing broad cross-corpus file diversity,
/// random byte-offset seeking inside large files, abbreviation-safe sentence segmentation,
/// balanced strategy/mutator quotas, live progress reporting, and cancellation safety.
/// </summary>
public sealed class MultiFileCorpusHarvester(IMorphologicalLexicon<UkMorphologyTag> lexicon)
{
    private const int StreamReadBufferBytes = 64 * 1024;
    private const long RandomSeekThresholdBytes = 32 * 1024;
    private const int MaxLinesPerLargeFileVisit = 350;
    private const long ProgressReportIntervalMs = 150;

    private static readonly FrozenSet<string> _abbreviationsNoSplit =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "м", "вул", "р", "рр", "ст", "проф", "акад", "доц", "див", "пор",
            "рис", "табл", "стор", "прим", "напр", "ім", "ін", "інш", "буд",
            "кв", "обл", "грн", "коп", "тис", "млн", "млрд", "т", "д", "п", "ч"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly IMorphologicalLexicon<UkMorphologyTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));

    public Result<StratifiedHarvestSummary> HarvestStratified(
        IReadOnlyList<string> corpusFiles,
        int casesPerBucket,
        int maxCasesPerFilePerPass,
        int seed,
        IProgress<TestGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(corpusFiles);

        if (corpusFiles.Count == 0)
            return CompilerErrors.EmptyCorpus();

        var sw = Stopwatch.StartNew();
        var rng = new Random(seed);
        var typoGenerator = new TypoGenerator(_lexicon, rng);
        var sentenceMutator = new SentenceTypoMutator(_lexicon);

        int totalBuckets = typoGenerator.TotalStrategyCount + SentenceTypoMutator.MutatorCount;
        int[] bucketCounts = new int[totalBuckets];
        int targetBenchCases = casesPerBucket * totalBuckets;
        int targetNegativeCases = Math.Max(40, casesPerBucket * 4);

        var benchmarkSuite = new GeneratedTypoBenchmarkSuite
        {
            Description = string.Create(
                CultureInfo.InvariantCulture,
                $"Stratified Ukrainian typographical benchmark (seed={seed}, quota={casesPerBucket}/bucket across {totalBuckets} buckets).")
        };

        var negativeSuite = new GeneratedNegativeImmunitySuite
        {
            Description = string.Create(
                CultureInfo.InvariantCulture,
                $"Clean Ukrainian prose & stress-mark immunity suite (seed={seed}).")
        };

        var state = new StratifiedHarvestState(
            typoGenerator,
            sentenceMutator,
            rng,
            bucketCounts,
            casesPerBucket,
            targetBenchCases,
            targetNegativeCases,
            benchmarkSuite,
            negativeSuite);

        List<string> files = [.. corpusFiles];
        bool hasLargeFiles = HasAnyLargeFile(files);
        int perFileCaseQuota = ResolvePerFilePassQuota(files.Count, targetBenchCases, maxCasesPerFilePerPass);
        int perFileNegQuota = files.Count >= targetNegativeCases ? 1 : Math.Max(1, Math.Min(2, maxCasesPerFilePerPass));
        int maxZeroYieldPasses = hasLargeFiles ? 3 : 1;
        int zeroYieldPasses = 0;
        int passNumber = 0;

        ReportHarvestProgress(progress, state, passNumber: 1, visited: 0, files.Count, force: true);

        try
        {
            while (!state.IsComplete)
            {
                cancellationToken.ThrowIfCancellationRequested();
                passNumber++;
                Shuffle(files, rng);
                int beforeTotal = benchmarkSuite.Cases.Count + negativeSuite.Cases.Count;

                for (int f = 0; f < files.Count && !state.IsComplete; f++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    bool forceRandomSeek = hasLargeFiles && (files.Count > 1 || passNumber > 1);
                    VisitFileForStratified(
                        files[f],
                        state,
                        perFileCaseQuota,
                        perFileNegQuota,
                        forceRandomSeek,
                        files.Count <= 2 ? int.MaxValue : MaxLinesPerLargeFileVisit,
                        cancellationToken);

                    ReportHarvestProgressIfDue(progress, state, passNumber, f + 1, files.Count);
                }

                int addedThisPass = (benchmarkSuite.Cases.Count + negativeSuite.Cases.Count) - beforeTotal;
                if (addedThisPass == 0)
                {
                    if (++zeroYieldPasses >= maxZeroYieldPasses)
                        break;
                }
                else
                {
                    zeroYieldPasses = 0;
                }
            }

            ReportHarvestProgress(progress, state, Math.Max(1, passNumber), files.Count, files.Count, force: true);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("HarvestStratified", ex.Message);
        }

        sw.Stop();

        var domainCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < benchmarkSuite.Cases.Count; i++)
        {
            string domain = benchmarkSuite.Cases[i].Domain;
            domainCounts[domain] = domainCounts.GetValueOrDefault(domain) + 1;
        }

        return Result<StratifiedHarvestSummary>.Ok(new StratifiedHarvestSummary(
            benchmarkSuite,
            negativeSuite,
            files.Count,
            state.ContributingFiles.Count,
            domainCounts,
            sw.Elapsed));
    }

    public Result<LegacyHarvestSummary> HarvestLegacy(
        IReadOnlyList<string> corpusFiles,
        int targetCases,
        int maxCasesPerFilePerPass,
        int seed,
        IProgress<TestGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(corpusFiles);

        if (corpusFiles.Count == 0)
            return CompilerErrors.EmptyCorpus();

        var sw = Stopwatch.StartNew();
        var rng = new Random(seed);
        var typoGenerator = new TypoGenerator(_lexicon, rng);
        var suite = new SpellingTestSuite();
        var state = new LegacyHarvestState(typoGenerator, rng, targetCases, suite);

        List<string> files = [.. corpusFiles];
        bool hasLargeFiles = HasAnyLargeFile(files);
        int perFileQuota = ResolvePerFilePassQuota(files.Count, targetCases, maxCasesPerFilePerPass);
        int maxZeroYieldPasses = hasLargeFiles ? 3 : 1;
        int zeroYieldPasses = 0;
        int passNumber = 0;

        ReportLegacyProgress(progress, state, passNumber: 1, visited: 0, files.Count, force: true);

        try
        {
            while (suite.Cases.Count < targetCases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                passNumber++;
                Shuffle(files, rng);
                int beforeCount = suite.Cases.Count;

                for (int f = 0; f < files.Count && suite.Cases.Count < targetCases; f++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    bool forceRandomSeek = hasLargeFiles && (files.Count > 1 || passNumber > 1);
                    VisitFileForLegacy(
                        files[f],
                        state,
                        perFileQuota,
                        forceRandomSeek,
                        files.Count <= 2 ? int.MaxValue : MaxLinesPerLargeFileVisit,
                        cancellationToken);

                    ReportLegacyProgressIfDue(progress, state, passNumber, f + 1, files.Count);
                }

                if (suite.Cases.Count == beforeCount)
                {
                    if (++zeroYieldPasses >= maxZeroYieldPasses)
                        break;
                }
                else
                {
                    zeroYieldPasses = 0;
                }
            }

            ReportLegacyProgress(progress, state, Math.Max(1, passNumber), files.Count, files.Count, force: true);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("HarvestLegacy", ex.Message);
        }

        sw.Stop();

        var categoryCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < suite.Cases.Count; i++)
        {
            string name = suite.Cases[i].Name;
            int sep = name.IndexOf('|');
            string category = sep > 0 ? name[..sep].Trim() : "General";
            categoryCounts[category] = categoryCounts.GetValueOrDefault(category) + 1;
        }

        return Result<LegacyHarvestSummary>.Ok(new LegacyHarvestSummary(
            suite,
            files.Count,
            state.ContributingFiles.Count,
            categoryCounts,
            sw.Elapsed));
    }

    private void VisitFileForStratified(
        string filePath,
        StratifiedHarvestState state,
        int perFileCaseQuota,
        int perFileNegQuota,
        bool allowRandomSeek,
        int maxLinesToRead,
        CancellationToken cancellationToken)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, StreamReadBufferBytes, FileOptions.SequentialScan);
        using StreamReader reader = OpenAlignedReader(fs, allowRandomSeek, state.Rng);

        int fileCasesAdded = 0;
        int fileNegsAdded = 0;
        int linesRead = 0;

        var sentences = new List<string>(8);
        var wordSpans = new List<WordTokenSpan>(16);
        var tupleSpans = new List<(int Start, int Length)>(16);
        var bucketOrder = new List<int>(state.BucketCounts.Length);

        string? line;
        while (linesRead < maxLinesToRead && (line = reader.ReadLine()) is not null)
        {
            if ((++linesRead & 0x3F) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            bool casesFullForFile = fileCasesAdded >= perFileCaseQuota || state.AllBucketsFull;
            bool negsFullForFile = fileNegsAdded >= perFileNegQuota || state.NegativeSuite.Cases.Count >= state.TargetNegativeCases;
            if (casesFullForFile && negsFullForFile)
                break;

            if (line.Length < 20)
                continue;

            ExtractCleanSentences(line, sentences);
            for (int s = 0; s < sentences.Count; s++)
            {
                if (state.IsComplete)
                    break;

                casesFullForFile = fileCasesAdded >= perFileCaseQuota || state.AllBucketsFull;
                negsFullForFile = fileNegsAdded >= perFileNegQuota || state.NegativeSuite.Cases.Count >= state.TargetNegativeCases;
                if (casesFullForFile && negsFullForFile)
                    break;

                string phrase = sentences[s];
                ExtractWordSpans(phrase, wordSpans);

                if (wordSpans.Count is < 4 or > 16)
                    continue;

                if (!IsCleanUkrainianSentence(phrase, wordSpans))
                    continue;

                if (!negsFullForFile &&
                    (casesFullForFile || state.Rng.Next(6) == 0) &&
                    state.UniqueNegatives.Add(phrase))
                {
                    state.NegativeSuite.Cases.Add(SentenceTypoMutator.CreateNegativeCase(phrase, state.NegativeSuite.Cases.Count + 1, state.Rng));
                    state.ContributingFiles.Add(filePath);
                    fileNegsAdded++;
                    continue;
                }

                if (casesFullForFile)
                    continue;

                FillOrderedUnderfilledBuckets(state.BucketCounts, state.CasesPerBucket, state.Rng, bucketOrder);
                int attempts = Math.Min(bucketOrder.Count, 12);

                for (int a = 0; a < attempts; a++)
                {
                    int bucket = bucketOrder[a];
                    if (TryProduceStratifiedCase(phrase, wordSpans, tupleSpans, bucket, state, out GeneratedTypoBenchmarkCase? produced))
                    {
                        state.BenchmarkSuite.Cases.Add(produced!);
                        state.BucketCounts[bucket]++;
                        state.ContributingFiles.Add(filePath);
                        fileCasesAdded++;
                        break;
                    }
                }
            }
        }
    }

    private void VisitFileForLegacy(
        string filePath,
        LegacyHarvestState state,
        int perFileQuota,
        bool allowRandomSeek,
        int maxLinesToRead,
        CancellationToken cancellationToken)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, StreamReadBufferBytes, FileOptions.SequentialScan);
        using StreamReader reader = OpenAlignedReader(fs, allowRandomSeek, state.Rng);

        int fileAdded = 0;
        int linesRead = 0;
        var sentences = new List<string>(8);
        var wordSpans = new List<WordTokenSpan>(16);
        var eligibleIndices = new List<int>(16);

        string? line;
        while (linesRead < maxLinesToRead &&
               fileAdded < perFileQuota &&
               state.Suite.Cases.Count < state.TargetCases &&
               (line = reader.ReadLine()) is not null)
        {
            if ((++linesRead & 0x3F) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            if (line.Length < 20)
                continue;

            ExtractCleanSentences(line, sentences);
            for (int s = 0; s < sentences.Count && fileAdded < perFileQuota && state.Suite.Cases.Count < state.TargetCases; s++)
            {
                string phrase = sentences[s];
                ExtractWordSpans(phrase, wordSpans);

                if (wordSpans.Count is < 4 or > 16)
                    continue;

                if (!IsCleanUkrainianSentence(phrase, wordSpans))
                    continue;

                eligibleIndices.Clear();
                for (int w = 0; w < wordSpans.Count; w++)
                {
                    if (wordSpans[w].Length >= 4)
                        eligibleIndices.Add(w);
                }

                if (eligibleIndices.Count == 0)
                    continue;

                int chosenIdx = eligibleIndices[state.Rng.Next(eligibleIndices.Count)];
                WordTokenSpan targetSpan = wordSpans[chosenIdx];
                string originalWord = phrase.Substring(targetSpan.Start, targetSpan.Length);
                string normalizedTarget = UkrainianWordNormalizer.NormalizeLookupQuery(originalWord);

                (string Typo, string Type)? generated = state.Generator.Generate(normalizedTarget);
                if (generated is null)
                    continue;

                string formattedTypo = MatchCapitalization(generated.Value.Typo, originalWord);
                string inputContext = string.Concat(
                    phrase.AsSpan(0, targetSpan.Start),
                    formattedTypo,
                    phrase.AsSpan(targetSpan.Start + targetSpan.Length));

                if (!state.UniqueInputs.Add(inputContext))
                    continue;

                state.Suite.Cases.Add(new SpellingTestCase
                {
                    Name = $"{generated.Value.Type} | {normalizedTarget}",
                    Input = inputContext,
                    Expected = originalWord
                });

                state.ContributingFiles.Add(filePath);
                fileAdded++;
            }
        }
    }

    private static bool TryProduceStratifiedCase(
        string phrase,
        List<WordTokenSpan> wordSpans,
        List<(int Start, int Length)> tupleSpans,
        int bucket,
        StratifiedHarvestState state,
        out GeneratedTypoBenchmarkCase? produced)
    {
        produced = null;

        if (bucket < state.Generator.TotalStrategyCount)
        {
            var eligible = new List<int>(wordSpans.Count);
            for (int i = 0; i < wordSpans.Count; i++)
            {
                if (wordSpans[i].Length >= 4)
                    eligible.Add(i);
            }

            if (eligible.Count == 0)
                return false;

            int chosenIdx = eligible[state.Rng.Next(eligible.Count)];
            WordTokenSpan targetSpan = wordSpans[chosenIdx];
            string originalWord = phrase.Substring(targetSpan.Start, targetSpan.Length);
            string normalizedTarget = UkrainianWordNormalizer.NormalizeLookupQuery(originalWord);

            ClassifiedTypoResult? generated = state.Generator.GenerateForBucket(normalizedTarget, bucket);
            if (!generated.HasValue)
                return false;

            ClassifiedTypoResult res = generated.Value;

            // Preserve authentic UTF-8 capitalization when generating Mojibake (TYP-M01)
            if (res.ErrorClassId == "TYP-M01")
            {
                ClassifiedTypoResult? casedMojibake = state.Generator.GenerateForBucket(originalWord, bucket);
                if (!casedMojibake.HasValue)
                    return false;

                res = casedMojibake.Value;
            }

            // Keep TYP-H16 (pRVIT -> Привіт) strictly on sentence-initial capitalized word so clean sentence matches
            if (res.ErrorClassId == "TYP-H16" && chosenIdx != 0)
            {
                if (wordSpans[0].Length < 5)
                    return false;

                targetSpan = wordSpans[0];
                originalWord = phrase.Substring(targetSpan.Start, targetSpan.Length);
                normalizedTarget = UkrainianWordNormalizer.NormalizeLookupQuery(originalWord);
                generated = state.Generator.GenerateForBucket(normalizedTarget, bucket);
                if (!generated.HasValue)
                    return false;
                res = generated.Value;
            }

            bool preserveRawCase = res.ErrorClassId is "TYP-H16" or "TYP-M01";
            string formattedTypo = preserveRawCase ? res.Typo : MatchCapitalization(res.Typo, originalWord);

            string inputSentence = string.Concat(
                phrase.AsSpan(0, targetSpan.Start),
                formattedTypo,
                phrase.AsSpan(targetSpan.Start + targetSpan.Length));

            if (!state.UniqueInputs.Add(inputSentence))
                return false;

            int seq = state.NextSequence();
            produced = new GeneratedTypoBenchmarkCase
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"{res.ErrorClassId}-{seq:D5}"),
                ErrorClassId = res.ErrorClassId,
                Domain = res.Domain,
                SeverityTier = res.Domain is "B" or "H" ? "Hard" : "Core",
                Input = inputSentence,
                TargetSpanText = formattedTypo,
                ExpectedTop1 = originalWord,
                ExpectedRuleId = res.ExpectedRuleId,
                ExpectedFixKind = "Replace",
                MustApplyCleanlyTo = phrase,
                VerifyConvergence = true,
                Tags = [res.Category]
            };
            return true;
        }

        tupleSpans.Clear();
        for (int i = 0; i < wordSpans.Count; i++)
            tupleSpans.Add((wordSpans[i].Start, wordSpans[i].Length));

        int mutatorSlot = bucket - state.Generator.TotalStrategyCount;
        int nextSeq = state.NextSequence();
        string id = string.Create(CultureInfo.InvariantCulture, $"SEN-{mutatorSlot:D2}-{nextSeq:D5}");

        GeneratedTypoBenchmarkCase? mutated = state.Mutator.TryMutateSentence(phrase, tupleSpans, mutatorSlot, state.Rng, id);
        if (mutated is null || !state.UniqueInputs.Add(mutated.Input))
            return false;

        produced = mutated;
        return true;
    }

    private bool IsCleanUkrainianSentence(string phrase, List<WordTokenSpan> wordSpans)
    {
        if (phrase.Contains(" - ", StringComparison.Ordinal) ||
            phrase.Contains("  ", StringComparison.Ordinal) ||
            phrase.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 0; i < phrase.Length; i++)
        {
            char c = phrase[i];
            if (char.IsDigit(c) || c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '<' or '>' or '{' or '}' or '@' or '#' or '/' or '\\')
                return false;
        }

        for (int i = 0; i < wordSpans.Count; i++)
        {
            WordTokenSpan span = wordSpans[i];
            if (span.Length == 0)
                return false;

            char firstChar = phrase[span.Start];
            if (i == 0 && !char.IsUpper(firstChar))
                return false;
            if (i > 0 && !char.IsLower(firstChar))
                return false;

            string rawWord = phrase.Substring(span.Start, span.Length);
            string normalized = UkrainianWordNormalizer.NormalizeLookupQuery(rawWord);
            if (UkrainianWordNormalizer.ContainsNonUkrainianChars(normalized.AsSpan()))
                return false;

            if (!_lexicon.Contains(normalized.AsSpan()))
                return false;
        }

        return true;
    }

    private static StreamReader OpenAlignedReader(FileStream fs, bool allowRandomSeek, Random rng)
    {
        if (allowRandomSeek && fs.Length > RandomSeekThresholdBytes)
        {
            long maxOffset = Math.Max(0L, fs.Length - 16_384L);
            long seekOffset = (long)(rng.NextDouble() * maxOffset);
            if (seekOffset > 0L)
            {
                fs.Seek(seekOffset, SeekOrigin.Begin);
                var seekReader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, StreamReadBufferBytes, leaveOpen: true);
                _ = seekReader.ReadLine(); // Discard partial UTF-8/line fragment after random byte seek
                return seekReader;
            }
        }

        return new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, StreamReadBufferBytes, leaveOpen: true);
    }

    private static void ExtractCleanSentences(string line, List<string> destination)
    {
        destination.Clear();
        int start = 0;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c is not ('.' or '!' or '?'))
                continue;

            bool atEnd = i == line.Length - 1;
            bool followedBySpace = !atEnd && char.IsWhiteSpace(line[i + 1]);
            if (!atEnd && !followedBySpace)
                continue;

            if (c == '.' && IsAbbreviationBeforeDot(line, i))
                continue;

            int end = i + 1;
            ReadOnlySpan<char> slice = line.AsSpan(start, end - start).Trim();
            if (slice.Length is >= 18 and <= 240 && char.IsLetter(slice[0]) && char.IsUpper(slice[0]))
                destination.Add(slice.ToString());

            start = end;
            while (start < line.Length && char.IsWhiteSpace(line[start]))
                start++;

            i = start - 1;
        }
    }

    private static bool IsAbbreviationBeforeDot(string line, int dotIndex)
    {
        int end = dotIndex;
        int start = end - 1;
        while (start >= 0 && char.IsLetter(line[start]))
            start--;

        start++;
        int len = end - start;
        if (len <= 0)
            return false;

        if (len == 1)
            return true;

        string prevWord = line.Substring(start, len);
        return _abbreviationsNoSplit.Contains(prevWord);
    }

    private static void ExtractWordSpans(string phrase, List<WordTokenSpan> destination)
    {
        destination.Clear();
        int i = 0;

        while (i < phrase.Length)
        {
            while (i < phrase.Length && !IsWordBodyChar(phrase[i]))
                i++;

            if (i >= phrase.Length)
                break;

            int start = i;
            while (i < phrase.Length && IsWordBodyChar(phrase[i]))
                i++;

            int end = i - 1;
            while (start <= end && IsJoiner(phrase[start]))
                start++;
            while (end >= start && IsJoiner(phrase[end]))
                end--;

            if (end >= start)
                destination.Add(new WordTokenSpan(start, end - start + 1));
        }
    }

    private static void FillOrderedUnderfilledBuckets(int[] counts, int quota, Random rng, List<int> output)
    {
        output.Clear();
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] < quota)
                output.Add(i);
        }

        for (int n = output.Count - 1; n > 0; n--)
        {
            int k = rng.Next(n + 1);
            (output[k], output[n]) = (output[n], output[k]);
        }

        output.Sort((a, b) => counts[a].CompareTo(counts[b]));
    }

    private static int ResolvePerFilePassQuota(int fileCount, int targetCases, int configuredMaxPerFile)
    {
        if (fileCount <= 1)
            return Math.Max(1, targetCases);

        if (fileCount >= targetCases)
            return 1;

        if (fileCount >= 20)
            return Math.Clamp(configuredMaxPerFile, 1, 4);

        return Math.Clamp((int)Math.Ceiling((double)targetCases / fileCount / 3.0d), 2, 20);
    }

    private static bool HasAnyLargeFile(List<string> files)
    {
        for (int i = 0; i < files.Count; i++)
        {
            var info = new FileInfo(files[i]);
            if (info.Exists && info.Length > RandomSeekThresholdBytes)
                return true;
        }

        return false;
    }

    private static void ReportHarvestProgressIfDue(
        IProgress<TestGenerationProgress>? progress,
        StratifiedHarvestState state,
        int passNumber,
        int visited,
        int totalFiles)
    {
        if (progress is null)
            return;

        long now = Environment.TickCount64;
        if (now - state.LastReportTickMs < ProgressReportIntervalMs)
            return;

        ReportHarvestProgress(progress, state, passNumber, visited, totalFiles, force: false);
    }

    private static void ReportHarvestProgress(
        IProgress<TestGenerationProgress>? progress,
        StratifiedHarvestState state,
        int passNumber,
        int visited,
        int totalFiles,
        bool force)
    {
        if (progress is null)
            return;

        if (force || Environment.TickCount64 - state.LastReportTickMs >= ProgressReportIntervalMs)
        {
            state.LastReportTickMs = Environment.TickCount64;
            progress.Report(new TestGenerationProgress(
                TestGenerationPhase.HarvestingCorpus,
                passNumber,
                visited,
                totalFiles,
                state.ContributingFiles.Count,
                state.BenchmarkSuite.Cases.Count,
                state.TargetBenchmarkCases,
                state.NegativeSuite.Cases.Count,
                state.TargetNegativeCases,
                GC.GetTotalMemory(forceFullCollection: false)));
        }
    }

    private static void ReportLegacyProgressIfDue(
        IProgress<TestGenerationProgress>? progress,
        LegacyHarvestState state,
        int passNumber,
        int visited,
        int totalFiles)
    {
        if (progress is null)
            return;

        if (Environment.TickCount64 - state.LastReportTickMs >= ProgressReportIntervalMs)
            ReportLegacyProgress(progress, state, passNumber, visited, totalFiles, force: false);
    }

    private static void ReportLegacyProgress(
        IProgress<TestGenerationProgress>? progress,
        LegacyHarvestState state,
        int passNumber,
        int visited,
        int totalFiles,
        bool force)
    {
        if (progress is null)
            return;

        if (force || Environment.TickCount64 - state.LastReportTickMs >= ProgressReportIntervalMs)
        {
            state.LastReportTickMs = Environment.TickCount64;
            progress.Report(new TestGenerationProgress(
                TestGenerationPhase.HarvestingCorpus,
                passNumber,
                visited,
                totalFiles,
                state.ContributingFiles.Count,
                state.Suite.Cases.Count,
                state.TargetCases,
                0,
                0,
                GC.GetTotalMemory(forceFullCollection: false)));
        }
    }

    private static string MatchCapitalization(string suggestion, string original)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        bool hasLetters = false;
        bool allUpper = true;

        foreach (char c in original)
        {
            if (!char.IsLetter(c))
                continue;

            hasLetters = true;
            if (!char.IsUpper(c))
            {
                allUpper = false;
                break;
            }
        }

        if (hasLetters && allUpper)
            return suggestion.ToUpper(UkrainianLexer.UkCulture);

        if (char.IsUpper(original[0]))
            return char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..];

        return suggestion;
    }

    private static bool IsWordBodyChar(char c) => char.IsLetterOrDigit(c) || IsJoiner(c);
    private static bool IsJoiner(char c) => c is '\'' or '’' or 'ʼ' or '-';

    private static void Shuffle(List<string> list, Random rng)
    {
        for (int n = list.Count - 1; n > 0; n--)
        {
            int k = rng.Next(n + 1);
            (list[k], list[n]) = (list[n], list[k]);
        }
    }

    private readonly record struct WordTokenSpan(int Start, int Length);

    private sealed class StratifiedHarvestState(
        TypoGenerator generator,
        SentenceTypoMutator mutator,
        Random rng,
        int[] bucketCounts,
        int casesPerBucket,
        int targetBenchmarkCases,
        int targetNegativeCases,
        GeneratedTypoBenchmarkSuite benchmarkSuite,
        GeneratedNegativeImmunitySuite negativeSuite)
    {
        private int _sequence;

        public TypoGenerator Generator { get; } = generator;
        public SentenceTypoMutator Mutator { get; } = mutator;
        public Random Rng { get; } = rng;
        public int[] BucketCounts { get; } = bucketCounts;
        public int CasesPerBucket { get; } = casesPerBucket;
        public int TargetBenchmarkCases { get; } = targetBenchmarkCases;
        public int TargetNegativeCases { get; } = targetNegativeCases;
        public GeneratedTypoBenchmarkSuite BenchmarkSuite { get; } = benchmarkSuite;
        public GeneratedNegativeImmunitySuite NegativeSuite { get; } = negativeSuite;
        public HashSet<string> UniqueInputs { get; } = new(StringComparer.Ordinal);
        public HashSet<string> UniqueNegatives { get; } = new(StringComparer.Ordinal);
        public HashSet<string> ContributingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long LastReportTickMs { get; set; }

        public bool AllBucketsFull
        {
            get
            {
                for (int i = 0; i < BucketCounts.Length; i++)
                {
                    if (BucketCounts[i] < CasesPerBucket)
                        return false;
                }

                return true;
            }
        }

        public bool IsComplete => AllBucketsFull && NegativeSuite.Cases.Count >= TargetNegativeCases;

        public int NextSequence() => ++_sequence;
    }

    private sealed class LegacyHarvestState(
        TypoGenerator generator,
        Random rng,
        int targetCases,
        SpellingTestSuite suite)
    {
        public TypoGenerator Generator { get; } = generator;
        public Random Rng { get; } = rng;
        public int TargetCases { get; } = targetCases;
        public SpellingTestSuite Suite { get; } = suite;
        public HashSet<string> UniqueInputs { get; } = new(StringComparer.Ordinal);
        public HashSet<string> ContributingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long LastReportTickMs { get; set; }
    }
}
