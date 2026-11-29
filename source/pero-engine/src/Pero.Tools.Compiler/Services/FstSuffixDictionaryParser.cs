using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Formats.Dictionary;
using Pero.Tools.Compiler.Contracts;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Parses raw morphological dictionary entries into compact arena-backed suffix transformation rules,
/// deduplicated paradigms, and staged Forward/Lemma DAWG graphs with byte-accurate progress tracking.
/// </summary>
public sealed class FstSuffixDictionaryParser
{
    private const int ProgressLineStride = 8_192;
    private const int ProgressTreeStride = 16_384;
    private const int StackNormalizeBufferChars = 256;
    private const int StreamReadBufferBytes = 1024 * 1024;

    private readonly IMorphologyCompilerPlugin _compilerPlugin;

    public FstSuffixDictionaryParser(IMorphologyCompilerPlugin compilerPlugin)
    {
        Guard.NotNull(compilerPlugin);
        _compilerPlugin = compilerPlugin;
    }

    public Result<FstSuffixDictionaryBuildData> Parse(
        IEnumerable<string> rawLines,
        FstBuildOptions options,
        IReadOnlyDictionary<string, byte>? frequencies = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(rawLines);
        Guard.NotNull(options);

        Result<FstSuffixDictionaryBuildData> entriesResult = ParseEntries(
            rawLines,
            options,
            totalInputBytes: 0,
            progress: null,
            cancellationToken);

        if (entriesResult.IsFailure)
            return entriesResult;

        FstSuffixDictionaryBuildData data = entriesResult.Value;

        BuildForwardTree(data, frequencies, progress: null, cancellationToken);
        BuildLemmaTree(data, progress: null, cancellationToken);

        return Result<FstSuffixDictionaryBuildData>.Ok(data);
    }

    public Result<FstSuffixDictionaryBuildData> ParseEntries(
        Stream inputStream,
        FstBuildOptions options,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(inputStream);
        Guard.NotNull(options);

        if (!inputStream.CanRead)
            return CompilerErrors.NonReadableStream();

        long totalBytes = inputStream.CanSeek ? inputStream.Length : 0L;
        using var reader = new StreamReader(inputStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, StreamReadBufferBytes, leaveOpen: true);

        return ParseEntriesCore(
            EnumerateStreamLines(reader),
            options,
            inputStream.CanSeek ? () => inputStream.Position : null,
            totalBytes,
            progress,
            cancellationToken);
    }

    public Result<FstSuffixDictionaryBuildData> ParseEntries(
        IEnumerable<string> rawLines,
        FstBuildOptions options,
        long totalInputBytes = 0,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(rawLines);
        Guard.NotNull(options);

        return ParseEntriesCore(rawLines, options, readPositionProvider: null, totalInputBytes, progress, cancellationToken);
    }

    public void BuildForwardTree(
        FstSuffixDictionaryBuildData data,
        IReadOnlyDictionary<string, byte>? frequencies,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(data);

        int entryCount = data.FormMap.Count;
        var sortedEntries = new (string Form, int HeadRuleIndex)[entryCount];
        int copyIndex = 0;

        foreach (var (form, headRuleIndex) in data.FormMap)
            sortedEntries[copyIndex++] = (form, headRuleIndex);

        data.FormMap.Clear();
        data.FormMap.TrimExcess();

        Array.Sort(sortedEntries, static (a, b) => string.CompareOrdinal(a.Form, b.Form));

        var forwardBuilder = new DawgBuilder<ForwardPayload>(
            static (a, b) => new ForwardPayload(Math.Max(a.Frequency, b.Frequency), MergeRuleIds(a.RuleIds, b.RuleIds)),
            expectedMinimizedCapacity: Math.Max(1024, entryCount / 3));

        var singleRuleCache = new ushort[data.Rules.Count][];
        var ruleScratch = new List<ushort>(8);
        ReportProgress(progress, FstBuildPhase.BuildingForwardDawg, 0, entryCount);

        for (int i = 0; i < sortedEntries.Length; i++)
        {
            if ((i & (ProgressTreeStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (i > 0)
                    ReportProgress(progress, FstBuildPhase.BuildingForwardDawg, i, entryCount);
            }

            (string form, int headIndex) = sortedEntries[i];
            byte frequency = frequencies is not null && frequencies.TryGetValue(form, out byte freq) ? freq : (byte)0;
            ushort[] uniqueRules = ExtractRuleIds(data.ForwardRuleStore, headIndex, ruleScratch, singleRuleCache);

            forwardBuilder.Insert(form, new ForwardPayload(frequency, uniqueRules));
            sortedEntries[i] = default;
        }

        data.ForwardRuleStore.Clear();
        data.ForwardRoot = forwardBuilder.Finish();
        CalculateMaxSubtreeFrequenciesIterative(data.ForwardRoot, cancellationToken);
        ReportProgress(progress, FstBuildPhase.BuildingForwardDawg, entryCount, entryCount);
    }

    public void BuildLemmaTree(
        FstSuffixDictionaryBuildData data,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(data);

        int lemmaCount = data.LemmaEntries.Count;
        ReportProgress(progress, FstBuildPhase.BuildingLemmaDawg, 0, lemmaCount);

        data.LemmaEntries.Sort(static (a, b) => string.CompareOrdinal(a.Lemma, b.Lemma));

        var lemmaBuilder = new DawgBuilder<LemmaPayload>(
            static (a, _) => a,
            expectedMinimizedCapacity: Math.Max(512, lemmaCount / 2));

        for (int i = 0; i < lemmaCount; i++)
        {
            if ((i & (ProgressTreeStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (i > 0)
                    ReportProgress(progress, FstBuildPhase.BuildingLemmaDawg, i, lemmaCount);
            }

            (string lemma, LemmaPayload payload) = data.LemmaEntries[i];
            lemmaBuilder.Insert(lemma, payload);
        }

        data.LemmaEntries.Clear();
        data.LemmaEntries.TrimExcess();

        data.LemmaRoot = lemmaBuilder.Finish();
        ReportProgress(progress, FstBuildPhase.BuildingLemmaDawg, lemmaCount, lemmaCount);
    }

    private Result<FstSuffixDictionaryBuildData> ParseEntriesCore(
        IEnumerable<string> rawLines,
        FstBuildOptions options,
        Func<long>? readPositionProvider,
        long totalInputBytes,
        IProgress<FstBuildProgress>? progress,
        CancellationToken cancellationToken)
    {
        Result optionsValidation = options.Validate();
        if (optionsValidation.IsFailure)
            return optionsValidation.ToFailure<FstSuffixDictionaryBuildData>();

        var data = new FstSuffixDictionaryBuildData();
        var ruleRegistry = new Dictionary<FlatMorphologyRule, ushort>();
        var reverseRuleRegistry = new Dictionary<FlatMorphologyRule, ushort>();

        Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> formLookup =
            data.FormMap.GetAlternateLookup<ReadOnlySpan<char>>();
        Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> lemmaLookup =
            data.LemmaMap.GetAlternateLookup<ReadOnlySpan<char>>();

        CultureInfo culture = options.EffectiveCulture;
        Span<char> formBuffer = stackalloc char[StackNormalizeBufferChars];
        Span<char> lemmaBuffer = stackalloc char[StackNormalizeBufferChars];

        int lineNumber = 0;
        long estimatedBytesRead = 0;

        ReportProgress(progress, FstBuildPhase.ParsingEntries, 0, totalInputBytes);

        foreach (string line in rawLines)
        {
            lineNumber++;
            if ((lineNumber & (ProgressLineStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long currentBytes = readPositionProvider?.Invoke() ?? estimatedBytesRead;
                ReportProgress(progress, FstBuildPhase.ParsingEntries, currentBytes, totalInputBytes);
            }

            if (readPositionProvider is null && totalInputBytes > 0)
                estimatedBytesRead += Encoding.UTF8.GetByteCount(line) + 1;

            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (!TryParseLineFields(line.AsSpan(), out ReadOnlySpan<char> rawForm, out ReadOnlySpan<char> rawLemma, out ReadOnlySpan<char> rawTag))
            {
                if (!options.SkipMalformedLines)
                    return CompilerErrors.MalformedDictionaryLine(lineNumber, TruncatePreview(line));

                data.SkippedLinesCount++;
                continue;
            }

            ReadOnlySpan<char> formSpan = NormalizeEntry(
                rawForm,
                formBuffer,
                options.LowercaseEntries,
                options.NormalizeApostrophes,
                culture,
                out string? formHeap);

            ReadOnlySpan<char> lemmaSpan = NormalizeEntry(
                rawLemma,
                lemmaBuffer,
                options.LowercaseEntries,
                options.NormalizeApostrophes,
                culture,
                out string? lemmaHeap);

            string tagString = rawTag.ToString();
            Result<ushort> tagResult = _compilerPlugin.GetOrAddTagId(tagString);
            if (tagResult.IsFailure)
                return tagResult.ToFailure<FstSuffixDictionaryBuildData>();

            ushort tagId = tagResult.Value;

            Result<ushort> forwardRuleIdResult = RegisterRule(
                formSpan,
                lemmaSpan,
                tagId,
                "forward",
                FstFormatConstants.MaxRulesCount,
                data,
                data.Rules,
                ruleRegistry);

            if (forwardRuleIdResult.IsFailure)
                return forwardRuleIdResult.ToFailure<FstSuffixDictionaryBuildData>();

            AppendRuleToMap(formLookup, formSpan, formHeap, data.ForwardRuleStore, forwardRuleIdResult.Value);

            Result<ushort> reverseRuleIdResult = RegisterRule(
                lemmaSpan,
                formSpan,
                tagId,
                "reverse",
                FstFormatConstants.MaxReverseRulesCount,
                data,
                data.ReverseRules,
                reverseRuleRegistry);

            if (reverseRuleIdResult.IsFailure)
                return reverseRuleIdResult.ToFailure<FstSuffixDictionaryBuildData>();

            AppendRuleToMap(lemmaLookup, lemmaSpan, lemmaHeap, data.ReverseRuleStore, reverseRuleIdResult.Value);
        }

        if (data.FormMap.Count == 0)
            return CompilerErrors.EmptyDictionarySource();

        ReportProgress(
            progress,
            FstBuildPhase.ParsingEntries,
            totalInputBytes > 0 ? totalInputBytes : lineNumber,
            totalInputBytes > 0 ? totalInputBytes : lineNumber);

        Result<byte[]> serializeTagsResult = _compilerPlugin.SerializeTags();
        if (serializeTagsResult.IsFailure)
            return serializeTagsResult.ToFailure<FstSuffixDictionaryBuildData>();

        data.TagsBlob = serializeTagsResult.Value;
        data.TagsetsCount = _compilerPlugin.TagCount;

        Result paradigmResult = BuildParadigms(data, progress, cancellationToken);
        if (paradigmResult.IsFailure)
            return paradigmResult.ToFailure<FstSuffixDictionaryBuildData>();

        data.EntryCount = checked((uint)data.FormMap.Count);
        data.LemmaCount = checked((uint)data.LemmaEntries.Count);
        data.ReleaseLemmaParsingState();

        return Result<FstSuffixDictionaryBuildData>.Ok(data);
    }

    private static IEnumerable<string> EnumerateStreamLines(StreamReader reader)
    {
        string? line;
        while ((line = reader.ReadLine()) is not null)
            yield return line;
    }

    private static ReadOnlySpan<char> NormalizeEntry(
        ReadOnlySpan<char> raw,
        Span<char> stackBuffer,
        bool lowercase,
        bool normalizeApostrophes,
        CultureInfo culture,
        out string? heapFallback)
    {
        heapFallback = null;
        if (!NeedsNormalization(raw, lowercase, normalizeApostrophes))
            return raw;

        if (raw.Length <= stackBuffer.Length)
        {
            int written;
            if (lowercase)
            {
                written = raw.ToLower(stackBuffer, culture);
                if (written < 0)
                    return NormalizeViaHeap(raw, lowercase, normalizeApostrophes, culture, out heapFallback);
            }
            else
            {
                raw.CopyTo(stackBuffer);
                written = raw.Length;
            }

            if (normalizeApostrophes)
                ReplaceTypographicApostrophes(stackBuffer[..written]);

            return stackBuffer[..written];
        }

        return NormalizeViaHeap(raw, lowercase, normalizeApostrophes, culture, out heapFallback);
    }

    private static ReadOnlySpan<char> NormalizeViaHeap(
        ReadOnlySpan<char> raw,
        bool lowercase,
        bool normalizeApostrophes,
        CultureInfo culture,
        out string? heapFallback)
    {
        string result = lowercase ? raw.ToString().ToLower(culture) : raw.ToString();
        if (normalizeApostrophes)
            result = result.Replace('’', '\'').Replace('ʼ', '\'');

        heapFallback = result;
        return result.AsSpan();
    }

    private static bool NeedsNormalization(ReadOnlySpan<char> span, bool lowercase, bool normalizeApostrophes)
    {
        foreach (char c in span)
        {
            if (lowercase && char.IsUpper(c))
                return true;

            if (normalizeApostrophes && c is '’' or 'ʼ')
                return true;
        }

        return false;
    }

    private static void ReplaceTypographicApostrophes(Span<char> span)
    {
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i] is '’' or 'ʼ')
                span[i] = '\'';
        }
    }

    private static void AppendRuleToMap(
        Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> lookup,
        ReadOnlySpan<char> keySpan,
        string? preAllocatedKey,
        CompactRuleStore store,
        ushort ruleId)
    {
        if (lookup.TryGetValue(keySpan, out int currentHead))
        {
            lookup[keySpan] = store.Prepend(currentHead, ruleId);
            return;
        }

        string keyString = preAllocatedKey ?? keySpan.ToString();
        lookup[keyString.AsSpan()] = store.Prepend(CompactRuleStore.NullIndex, ruleId);
    }

    private static Result<ushort> RegisterRule(
        ReadOnlySpan<char> sourceWord,
        ReadOnlySpan<char> targetWord,
        ushort tagId,
        string ruleKind,
        int maxAllowedCount,
        FstSuffixDictionaryBuildData data,
        List<FlatMorphologyRule> targetRules,
        Dictionary<FlatMorphologyRule, ushort> registry)
    {
        Result<MorphologyRule> ruleResult = RuleGenerator.Generate(sourceWord, targetWord, tagId);
        if (ruleResult.IsFailure)
            return ruleResult.ToFailure<ushort>();

        FlatMorphologyRule flat = CreateFlatRule(ruleResult.Value, data.SuffixPool, data.SuffixRegistry);
        if (!registry.TryGetValue(flat, out ushort ruleId))
        {
            if (targetRules.Count >= maxAllowedCount)
                return CompilerErrors.RuleLimitExceeded(ruleKind, maxAllowedCount);

            ruleId = checked((ushort)targetRules.Count);
            registry[flat] = ruleId;
            targetRules.Add(flat);
        }

        return Result<ushort>.Ok(ruleId);
    }

    private static FlatMorphologyRule CreateFlatRule(
        MorphologyRule rule,
        StringBuilder pool,
        Dictionary<string, (uint Offset, byte Length)> registry)
    {
        if (!registry.TryGetValue(rule.AddSuffix, out (uint Offset, byte Length) info))
        {
            info = (checked((uint)pool.Length), checked((byte)rule.AddSuffix.Length));
            pool.Append(rule.AddSuffix);
            registry[rule.AddSuffix] = info;
        }

        return new FlatMorphologyRule(rule.CutLength, info.Offset, info.Length, rule.TagId);
    }

    private static Result BuildParadigms(
        FstSuffixDictionaryBuildData data,
        IProgress<FstBuildProgress>? progress,
        CancellationToken cancellationToken)
    {
        int totalLemmas = data.LemmaMap.Count;
        var paradigmRegistry = new Dictionary<ParadigmKey, ushort>();
        data.LemmaEntries = new List<(string Lemma, LemmaPayload Payload)>(totalLemmas);
        var ruleScratch = new List<ushort>(32);

        ReportProgress(progress, FstBuildPhase.BuildingParadigms, 0, totalLemmas);
        int processed = 0;

        foreach (var (lemma, headIndex) in data.LemmaMap)
        {
            if ((processed & (ProgressTreeStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (processed > 0)
                    ReportProgress(progress, FstBuildPhase.BuildingParadigms, processed, totalLemmas);
            }

            data.ReverseRuleStore.CopyDistinctRules(headIndex, ruleScratch);
            ushort[] uniqueRules = [.. ruleScratch];
            var key = new ParadigmKey(uniqueRules);

            if (!paradigmRegistry.TryGetValue(key, out ushort paradigmId))
            {
                if (data.Paradigms.Count >= FstFormatConstants.MaxParadigmsCount)
                    return CompilerErrors.ParadigmLimitExceeded(FstFormatConstants.MaxParadigmsCount);

                paradigmId = checked((ushort)data.Paradigms.Count);
                paradigmRegistry[key] = paradigmId;
                data.Paradigms.Add(uniqueRules);
            }

            data.LemmaEntries.Add((lemma, new LemmaPayload(paradigmId)));
            processed++;
        }

        ReportProgress(progress, FstBuildPhase.BuildingParadigms, totalLemmas, totalLemmas);
        return Result.Ok();
    }

    private static ushort[] ExtractRuleIds(
        CompactRuleStore store,
        int headIndex,
        List<ushort> ruleScratch,
        ushort[][] singleRuleCache)
    {
        int count = store.CopyDistinctRules(headIndex, ruleScratch);
        if (count == 1)
        {
            ushort singleId = ruleScratch[0];
            return singleRuleCache[singleId] ??= [singleId];
        }

        return [.. ruleScratch];
    }

    private static ushort[] MergeRuleIds(ushort[] left, ushort[] right)
    {
        if (left.Length == 0)
            return right;
        if (right.Length == 0)
            return left;

        var merged = new List<ushort>(left.Length + right.Length);
        merged.AddRange(left);
        merged.AddRange(right);
        merged.Sort();

        Span<ushort> span = CollectionsMarshal.AsSpan(merged);
        int writeIdx = 1;
        ushort last = span[0];

        for (int i = 1; i < span.Length; i++)
        {
            if (span[i] == last)
                continue;

            span[writeIdx++] = span[i];
            last = span[i];
        }

        return span[..writeIdx].ToArray();
    }

    private static void CalculateMaxSubtreeFrequenciesIterative(
        FstNode<ForwardPayload> root,
        CancellationToken cancellationToken)
    {
        var computed = new HashSet<FstNode<ForwardPayload>>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(FstNode<ForwardPayload> Node, bool Expanded)>();
        stack.Push((root, false));

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (FstNode<ForwardPayload> node, bool expanded) = stack.Pop();

            if (computed.Contains(node))
                continue;

            ReadOnlySpan<FstArc<ForwardPayload>> arcs = node.GetArcsSpan();

            if (!expanded)
            {
                stack.Push((node, true));
                for (int i = 0; i < arcs.Length; i++)
                {
                    FstNode<ForwardPayload> child = arcs[i].Target;
                    if (!computed.Contains(child))
                        stack.Push((child, false));
                }

                continue;
            }

            byte maxFrequency = node.Payload?.Frequency ?? 0;
            for (int i = 0; i < arcs.Length; i++)
            {
                byte childFreq = arcs[i].Target.MaxFrequencyInSubtree;
                if (childFreq > maxFrequency)
                    maxFrequency = childFreq;
            }

            node.MaxFrequencyInSubtree = maxFrequency;
            computed.Add(node);
        }
    }

    private static void ReportProgress(
        IProgress<FstBuildProgress>? progress,
        FstBuildPhase phase,
        long processed,
        long total)
    {
        if (progress is null)
            return;

        progress.Report(new FstBuildProgress(
            phase,
            processed,
            total,
            GC.GetTotalMemory(forceFullCollection: false)));
    }

    private static bool TryParseLineFields(
        ReadOnlySpan<char> line,
        out ReadOnlySpan<char> form,
        out ReadOnlySpan<char> lemma,
        out ReadOnlySpan<char> tag)
    {
        form = default;
        lemma = default;
        tag = default;

        int start1 = SkipWhiteSpace(line, 0);
        if (start1 >= line.Length)
            return false;

        int end1 = FindWhiteSpace(line, start1);
        form = line[start1..end1];

        int start2 = SkipWhiteSpace(line, end1);
        if (start2 >= line.Length)
            return false;

        int end2 = FindWhiteSpace(line, start2);
        lemma = line[start2..end2];

        int start3 = SkipWhiteSpace(line, end2);
        if (start3 >= line.Length)
            return false;

        int end3 = FindWhiteSpace(line, start3);
        tag = line[start3..end3];

        return !form.IsEmpty && !lemma.IsEmpty && !tag.IsEmpty;
    }

    private static int SkipWhiteSpace(ReadOnlySpan<char> span, int start)
    {
        while (start < span.Length && char.IsWhiteSpace(span[start]))
            start++;

        return start;
    }

    private static int FindWhiteSpace(ReadOnlySpan<char> span, int start)
    {
        while (start < span.Length && !char.IsWhiteSpace(span[start]))
            start++;

        return start;
    }

    private static string TruncatePreview(string line) =>
        line.Length <= 80 ? line : string.Concat(line.AsSpan(0, 80), "...");

    private readonly struct ParadigmKey(ushort[] ruleIds) : IEquatable<ParadigmKey>
    {
        private readonly ushort[] _ruleIds = ruleIds;
        private readonly int _hashCode = ComputeHash(ruleIds);

        public bool Equals(ParadigmKey other) =>
            _ruleIds.AsSpan().SequenceEqual(other._ruleIds);

        public override bool Equals(object? obj) =>
            obj is ParadigmKey other && Equals(other);

        public override int GetHashCode() => _hashCode;

        private static int ComputeHash(ushort[] ruleIds)
        {
            var hash = new HashCode();
            foreach (ushort id in ruleIds)
                hash.Add(id);

            return hash.ToHashCode();
        }
    }
}
