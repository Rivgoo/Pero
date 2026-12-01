using System.IO.Compression;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Formats.Dictionary;
using Pero.Formats.Headers;

namespace Pero.Engine.Data.Fst;

/// <summary>
/// Non-generic factory entry point for loading and validating compressed Format v2 <c>.perodic</c> lexicons.
/// </summary>
public static class FstMorphologicalLexicon
{
    private const string ArtifactName = "dictionary.perodic";

    public static Result<FstMorphologicalLexicon<TTag>> Load<TTag>(
        Stream inputStream,
        IMorphologyDecoder<TTag> decoder,
        LanguageCode? expectedLanguage = null)
        where TTag : MorphologicalTag
    {
        ArgumentNullException.ThrowIfNull(inputStream);
        ArgumentNullException.ThrowIfNull(decoder);

        try
        {
            using var deflateStream = new DeflateStream(inputStream, CompressionMode.Decompress, leaveOpen: true);

            Result<FstBinaryHeaderV2> headerResult = ValidateHeader(FstBinaryHeaderV2.ReadFrom(deflateStream), expectedLanguage);
            if (headerResult.IsFailure)
                return headerResult.ToFailure<FstMorphologicalLexicon<TTag>>();

            FstBinaryHeaderV2 header = headerResult.Value;
            var reader = new Crc32PayloadReader(deflateStream);

            byte[] tagsBlob = reader.ReadBytes(checked((int)header.TagsBlobSize));
            Result<TTag[]> decodeResult = decoder.Decode(tagsBlob);
            if (decodeResult.IsFailure)
                return decodeResult.ToFailure<FstMorphologicalLexicon<TTag>>();

            int suffixPoolBytesCount = checked((int)reader.ReadUInt32());
            byte[] suffixPoolBytes = reader.ReadBytes(suffixPoolBytesCount);
            char[] suffixPool = Encoding.UTF8.GetChars(suffixPoolBytes);

            FlatMorphologyRule[] rules = ReadRules(reader, header.RulesCount);
            FlatMorphologyRule[] reverseRules = ReadRules(reader, header.ReverseRulesCount);
            ushort[][] paradigms = ReadParadigms(reader, header.ParadigmsCount);

            byte[] forwardFst = reader.ReadBytes(checked((int)header.FstSize));
            byte[] lemmaFst = reader.ReadBytes(checked((int)header.LemmaFstSize));

            return FinalizeAndValidate(
                header,
                decodeResult.Value,
                suffixPool,
                rules,
                reverseRules,
                paradigms,
                forwardFst,
                lemmaFst,
                reader.FinalizeCrc32());
        }
        catch (EndOfStreamException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Unexpected end of compressed stream: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid deflate stream data: {ex.Message}");
        }
        catch (DecoderFallbackException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid UTF-8 suffix pool encoding: {ex.Message}");
        }
        catch (OverflowException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Binary payload size exceeds runtime capacity: {ex.Message}");
        }
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(ArtifactName, ex.Message);
        }
    }

    public static async Task<Result<FstMorphologicalLexicon<TTag>>> LoadAsync<TTag>(
        Stream inputStream,
        IMorphologyDecoder<TTag> decoder,
        LanguageCode? expectedLanguage = null,
        CancellationToken cancellationToken = default)
        where TTag : MorphologicalTag
    {
        ArgumentNullException.ThrowIfNull(inputStream);
        ArgumentNullException.ThrowIfNull(decoder);

        if (cancellationToken.IsCancellationRequested)
            return EngineErrors.AnalysisCancelled();

        try
        {
            await using var deflateStream = new DeflateStream(inputStream, CompressionMode.Decompress, leaveOpen: true);

            byte[] headerBuffer = new byte[FstFormatConstants.HeaderSizeBytes];
            int headerRead = await deflateStream.ReadAtLeastAsync(
                headerBuffer,
                FstFormatConstants.HeaderSizeBytes,
                throwOnEndOfStream: false,
                cancellationToken).ConfigureAwait(false);

            HeaderParseOutcome<FstBinaryHeaderV2> rawOutcome = headerRead < FstFormatConstants.HeaderSizeBytes
                ? new HeaderParseOutcome<FstBinaryHeaderV2>(
                    HeaderParseStatus.Truncated,
                    default,
                    DiagnosticMessage: $"Expected {FstFormatConstants.HeaderSizeBytes}-byte FST header, got {headerRead} bytes.")
                : FstBinaryHeaderV2.ReadFrom(headerBuffer);

            Result<FstBinaryHeaderV2> headerResult = ValidateHeader(rawOutcome, expectedLanguage);
            if (headerResult.IsFailure)
                return headerResult.ToFailure<FstMorphologicalLexicon<TTag>>();

            FstBinaryHeaderV2 header = headerResult.Value;
            var reader = new Crc32PayloadReader(deflateStream);

            byte[] tagsBlob = await reader.ReadBytesAsync(checked((int)header.TagsBlobSize), cancellationToken).ConfigureAwait(false);
            Result<TTag[]> decodeResult = decoder.Decode(tagsBlob);
            if (decodeResult.IsFailure)
                return decodeResult.ToFailure<FstMorphologicalLexicon<TTag>>();

            int suffixPoolBytesCount = checked((int)await reader.ReadUInt32Async(cancellationToken).ConfigureAwait(false));
            byte[] suffixPoolBytes = await reader.ReadBytesAsync(suffixPoolBytesCount, cancellationToken).ConfigureAwait(false);
            char[] suffixPool = Encoding.UTF8.GetChars(suffixPoolBytes);

            FlatMorphologyRule[] rules = await ReadRulesAsync(reader, header.RulesCount, cancellationToken).ConfigureAwait(false);
            FlatMorphologyRule[] reverseRules = await ReadRulesAsync(reader, header.ReverseRulesCount, cancellationToken).ConfigureAwait(false);
            ushort[][] paradigms = await ReadParadigmsAsync(reader, header.ParadigmsCount, cancellationToken).ConfigureAwait(false);

            byte[] forwardFst = await reader.ReadBytesAsync(checked((int)header.FstSize), cancellationToken).ConfigureAwait(false);
            byte[] lemmaFst = await reader.ReadBytesAsync(checked((int)header.LemmaFstSize), cancellationToken).ConfigureAwait(false);

            return FinalizeAndValidate(
                header,
                decodeResult.Value,
                suffixPool,
                rules,
                reverseRules,
                paradigms,
                forwardFst,
                lemmaFst,
                reader.FinalizeCrc32());
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (EndOfStreamException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Unexpected end of compressed stream: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid deflate stream data: {ex.Message}");
        }
        catch (DecoderFallbackException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid UTF-8 suffix pool encoding: {ex.Message}");
        }
        catch (OverflowException ex)
        {
            return EngineErrors.CorruptedBinary(ArtifactName, $"Binary payload size exceeds runtime capacity: {ex.Message}");
        }
        catch (IOException ex)
        {
            return EngineErrors.ResourceReadFailed(ArtifactName, ex.Message);
        }
    }

    private static Result<FstBinaryHeaderV2> ValidateHeader(
        HeaderParseOutcome<FstBinaryHeaderV2> outcome,
        LanguageCode? expectedLanguage)
    {
        if (!outcome.IsSuccess)
        {
            return outcome.Status == HeaderParseStatus.UnsupportedVersion
                ? EngineErrors.UnsupportedBinaryVersion(ArtifactName, outcome.FoundVersion, FstFormatConstants.FormatVersion)
                : EngineErrors.CorruptedBinary(ArtifactName, outcome.DiagnosticMessage ?? "Invalid FST header.");
        }

        Result<LanguageCode> parsedLang = LanguageCode.Parse(outcome.Header.LanguageCode);
        if (parsedLang.IsFailure)
            return EngineErrors.CorruptedBinary(ArtifactName, $"Invalid header language code '{outcome.Header.LanguageCode}'.");

        if (expectedLanguage.HasValue && parsedLang.Value != expectedLanguage.Value)
        {
            return EngineErrors.CorruptedBinary(
                ArtifactName,
                $"Expected lexicon language '{expectedLanguage.Value}', but found '{parsedLang.Value}'.");
        }

        return Result<FstBinaryHeaderV2>.Ok(outcome.Header);
    }

    private static Result<FstMorphologicalLexicon<TTag>> FinalizeAndValidate<TTag>(
        FstBinaryHeaderV2 header,
        TTag[] tagsets,
        char[] suffixPool,
        FlatMorphologyRule[] rules,
        FlatMorphologyRule[] reverseRules,
        ushort[][] paradigms,
        byte[] forwardFst,
        byte[] lemmaFst,
        uint actualCrc)
        where TTag : MorphologicalTag
    {
        if (actualCrc != header.PayloadCrc32)
            return EngineErrors.ChecksumMismatch(ArtifactName, header.PayloadCrc32, actualCrc);

        if (!ValidateRules(rules, suffixPool.Length, tagsets.Length, "forward", out string? ruleError) ||
            !ValidateRules(reverseRules, suffixPool.Length, tagsets.Length, "reverse", out ruleError))
        {
            return EngineErrors.CorruptedBinary(ArtifactName, ruleError!);
        }

        if (!ValidateParadigms(paradigms, reverseRules.Length, out string? paradigmError))
            return EngineErrors.CorruptedBinary(ArtifactName, paradigmError!);

        var reader = new FstAutomatonReader(forwardFst, lemmaFst);
        if (!reader.ValidateStructure(rules.Length, paradigms.Length, out string? fstError))
            return EngineErrors.CorruptedBinary(ArtifactName, fstError!);

        LanguageCode language = LanguageCode.Parse(header.LanguageCode).Value;
        var metadata = new LexiconMetadata(language, header.EntryCount, header.LemmaCount, FstFormatConstants.FormatVersion);

        return Result<FstMorphologicalLexicon<TTag>>.Ok(new FstMorphologicalLexicon<TTag>(
            metadata,
            reader,
            tagsets,
            suffixPool,
            rules,
            reverseRules,
            paradigms));
    }

    private static FlatMorphologyRule[] ReadRules(Crc32PayloadReader reader, uint count)
    {
        if (count == 0)
            return [];

        int intCount = checked((int)count);
        byte[] bytes = reader.ReadBytes(checked(intCount * FlatMorphologyRule.SerializedSizeBytes));
        var rules = new FlatMorphologyRule[intCount];

        for (int i = 0; i < intCount; i++)
            rules[i] = FlatMorphologyRule.ReadFrom(bytes.AsSpan(i * FlatMorphologyRule.SerializedSizeBytes, FlatMorphologyRule.SerializedSizeBytes));

        return rules;
    }

    private static async Task<FlatMorphologyRule[]> ReadRulesAsync(
        Crc32PayloadReader reader,
        uint count,
        CancellationToken cancellationToken)
    {
        if (count == 0)
            return [];

        int intCount = checked((int)count);
        byte[] bytes = await reader.ReadBytesAsync(
            checked(intCount * FlatMorphologyRule.SerializedSizeBytes),
            cancellationToken).ConfigureAwait(false);

        var rules = new FlatMorphologyRule[intCount];
        for (int i = 0; i < intCount; i++)
            rules[i] = FlatMorphologyRule.ReadFrom(bytes.AsSpan(i * FlatMorphologyRule.SerializedSizeBytes, FlatMorphologyRule.SerializedSizeBytes));

        return rules;
    }

    private static ushort[][] ReadParadigms(Crc32PayloadReader reader, uint count)
    {
        if (count == 0)
            return [];

        int intCount = checked((int)count);
        var paradigms = new ushort[intCount][];

        for (int i = 0; i < intCount; i++)
        {
            ushort length = reader.ReadUInt16();
            paradigms[i] = reader.ReadUInt16Array(length);
        }

        return paradigms;
    }

    private static async Task<ushort[][]> ReadParadigmsAsync(
        Crc32PayloadReader reader,
        uint count,
        CancellationToken cancellationToken)
    {
        if (count == 0)
            return [];

        int intCount = checked((int)count);
        var paradigms = new ushort[intCount][];

        for (int i = 0; i < intCount; i++)
        {
            ushort length = await reader.ReadUInt16Async(cancellationToken).ConfigureAwait(false);
            paradigms[i] = await reader.ReadUInt16ArrayAsync(length, cancellationToken).ConfigureAwait(false);
        }

        return paradigms;
    }

    private static bool ValidateRules(
        FlatMorphologyRule[] rules,
        int suffixPoolLength,
        int tagsetsCount,
        string kind,
        out string? error)
    {
        for (int i = 0; i < rules.Length; i++)
        {
            FlatMorphologyRule rule = rules[i];
            if (rule.TagId >= tagsetsCount)
            {
                error = $"Invalid {kind} rule #{i}: TagId {rule.TagId} exceeds tagsets count {tagsetsCount}.";
                return false;
            }

            ulong suffixEnd = (ulong)rule.SuffixOffset + rule.SuffixLength;
            if (suffixEnd > (ulong)suffixPoolLength)
            {
                error = $"Invalid {kind} rule #{i}: suffix slice [{rule.SuffixOffset}..{suffixEnd}) exceeds pool length {suffixPoolLength}.";
                return false;
            }
        }

        error = null;
        return true;
    }

    private static bool ValidateParadigms(ushort[][] paradigms, int reverseRulesCount, out string? error)
    {
        for (int i = 0; i < paradigms.Length; i++)
        {
            ushort[] ruleIds = paradigms[i];
            for (int j = 0; j < ruleIds.Length; j++)
            {
                if (ruleIds[j] >= reverseRulesCount)
                {
                    error = $"Invalid paradigm #{i}: reverse rule ID {ruleIds[j]} exceeds count {reverseRulesCount}.";
                    return false;
                }
            }
        }

        error = null;
        return true;
    }
}

/// <summary>
/// Read-only FST-backed morphological lexicon exposing zero-allocation lookups, morphological analysis,
/// paradigm generation, and lazy iterative surface-form enumeration.
/// </summary>
public sealed class FstMorphologicalLexicon<TTag> : IMorphologicalLexicon<TTag>
    where TTag : MorphologicalTag
{
    private readonly FstAutomatonReader _reader;
    private readonly TTag[] _tagsets;
    private readonly char[] _suffixPool;
    private readonly FlatMorphologyRule[] _rules;
    private readonly FlatMorphologyRule[] _reverseRules;
    private readonly ushort[][] _paradigms;

    internal FstMorphologicalLexicon(
        LexiconMetadata metadata,
        FstAutomatonReader reader,
        TTag[] tagsets,
        char[] suffixPool,
        FlatMorphologyRule[] rules,
        FlatMorphologyRule[] reverseRules,
        ushort[][] paradigms)
    {
        Metadata = metadata;
        _reader = reader;
        _tagsets = tagsets;
        _suffixPool = suffixPool;
        _rules = rules;
        _reverseRules = reverseRules;
        _paradigms = paradigms;
    }

    public LexiconMetadata Metadata { get; }

    internal FstAutomatonReader AutomatonReader => _reader;

    public bool Contains(ReadOnlySpan<char> word)
    {
        if (word.IsEmpty)
            return false;

        return _reader.TryFindFinalForwardNode(word, out _);
    }

    public bool TryGetFrequencyAndTags(ReadOnlySpan<char> word, out byte frequency, out TTag[] tags)
    {
        frequency = 0;
        tags = [];

        if (word.IsEmpty || !_reader.TryFindFinalForwardNode(word, out int payloadOffset))
            return false;

        if (!_reader.TryReadForwardPayload(payloadOffset, out frequency, out int ruleIdsOffset, out ushort ruleCount))
            return false;

        if (ruleCount > 0)
        {
            tags = new TTag[ruleCount];
            for (int i = 0; i < ruleCount; i++)
            {
                ushort ruleId = _reader.ReadForwardRuleId(ruleIdsOffset, i);
                tags[i] = _tagsets[_rules[ruleId].TagId];
            }
        }

        return true;
    }

    public IReadOnlyList<MorphologicalEntry> Analyze(string word)
    {
        ArgumentNullException.ThrowIfNull(word);

        if (word.Length == 0 || !_reader.TryFindFinalForwardNode(word.AsSpan(), out int payloadOffset))
            return [];

        if (!_reader.TryReadForwardPayload(payloadOffset, out _, out int ruleIdsOffset, out ushort ruleCount) || ruleCount == 0)
            return [];

        var entries = new List<MorphologicalEntry>(ruleCount);
        for (int i = 0; i < ruleCount; i++)
        {
            ushort ruleId = _reader.ReadForwardRuleId(ruleIdsOffset, i);
            FlatMorphologyRule rule = _rules[ruleId];
            string lemma = ApplyRule(word, rule);
            entries.Add(new MorphologicalEntry(lemma, _tagsets[rule.TagId]));
        }

        return entries;
    }

    public IReadOnlyList<WordForm<TTag>> GetAllForms(string lemma)
    {
        ArgumentNullException.ThrowIfNull(lemma);

        if (lemma.Length == 0 || !_reader.TryFindParadigmId(lemma.AsSpan(), out ushort paradigmId))
            return [];

        ushort[] ruleIds = _paradigms[paradigmId];
        if (ruleIds.Length == 0)
            return [];

        var forms = new List<WordForm<TTag>>(ruleIds.Length);
        foreach (ushort ruleId in ruleIds)
        {
            FlatMorphologyRule rule = _reverseRules[ruleId];
            string form = ApplyRule(lemma, rule);
            forms.Add(new WordForm<TTag>(form, _tagsets[rule.TagId]));
        }

        return forms;
    }

    /// <summary>
    /// Lazily enumerates every surface word form and quantized corpus frequency stored in the forward FST
    /// using an iterative traversal without exposing raw automaton buffers.
    /// </summary>
    public IEnumerable<(string Word, byte Frequency)> EnumerateSurfaceForms(CancellationToken cancellationToken = default)
    {
        if (_reader.IsForwardEmpty)
            yield break;

        if (!_reader.TryReadForwardNodeForFuzzy(0, out bool rootFinal, out int rootPayload, out int rootArcs, out byte rootArcCount))
            yield break;

        if (rootFinal && _reader.TryReadForwardPayload(rootPayload, out byte rootFreq, out _, out _))
            yield return (string.Empty, rootFreq);

        var stack = new Stack<TraversalFrame>(64);
        char[] pathBuffer = new char[128];
        stack.Push(new TraversalFrame(rootArcs, rootArcCount, 0));
        int visited = 0;

        while (stack.Count > 0)
        {
            if ((++visited & 0xFFF) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            TraversalFrame frame = stack.Pop();
            if (frame.NextArcIndex >= frame.ArcCount)
                continue;

            int depth = stack.Count;
            _reader.ReadForwardArc(frame.ArcsOffset, frame.NextArcIndex, out char transitionChar, out int nextOffset);
            stack.Push(new TraversalFrame(frame.ArcsOffset, frame.ArcCount, frame.NextArcIndex + 1));

            if (nextOffset < 0)
                continue;

            if (depth >= pathBuffer.Length)
                Array.Resize(ref pathBuffer, pathBuffer.Length * 2);

            pathBuffer[depth] = transitionChar;

            if (!_reader.TryReadForwardNodeForFuzzy(nextOffset, out bool isFinal, out int payloadOffset, out int childArcs, out byte childArcCount))
                continue;

            if (isFinal && _reader.TryReadForwardPayload(payloadOffset, out byte freq, out _, out _))
                yield return (new string(pathBuffer, 0, depth + 1), freq);

            if (childArcCount > 0)
                stack.Push(new TraversalFrame(childArcs, childArcCount, 0));
        }
    }

    internal TTag GetTagForForwardRule(ushort ruleId) => _tagsets[_rules[ruleId].TagId];

    private string ApplyRule(string source, FlatMorphologyRule rule)
    {
        if (rule.CutLength > source.Length)
            return source;

        int prefixLen = source.Length - rule.CutLength;
        int totalLen = prefixLen + rule.SuffixLength;
        var state = (Source: source, Rule: rule, Pool: _suffixPool, PrefixLen: prefixLen);

        return string.Create(totalLen, state, static (span, st) =>
        {
            st.Source.AsSpan(0, st.PrefixLen).CopyTo(span);
            var suffixSpan = new ReadOnlySpan<char>(st.Pool, (int)st.Rule.SuffixOffset, st.Rule.SuffixLength);
            suffixSpan.CopyTo(span.Slice(st.PrefixLen));
        });
    }

    private readonly record struct TraversalFrame(int ArcsOffset, byte ArcCount, int NextArcIndex);
}
