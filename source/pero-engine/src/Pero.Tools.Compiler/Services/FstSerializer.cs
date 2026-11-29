using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Formats.Checksums;
using Pero.Formats.Dictionary;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

public readonly record struct FstSerializedStats(
    int ForwardFstBytes,
    int LemmaFstBytes,
    uint PayloadCrc32,
    int ForwardNodesCount = 0,
    int LemmaNodesCount = 0);

public readonly record struct SerializedGraphArtifact(
    byte[] Bytes,
    int NodeCount);

/// <summary>
/// Allocation-free Format v2 binary FST serializer using reusable arc sort buffers,
/// staged graph serialization, chunked Deflate compression progress, and IEEE CRC-32 payload integrity.
/// </summary>
public sealed class FstSerializer
{
    private const int ProgressNodeStride = 16_384;
    private const int CompressionChunkBytes = 131_072; // 128 KB

    public Result<FstSerializedStats> WriteFlatBinary(
        Stream outputStream,
        LanguageCode language,
        FstSuffixDictionaryBuildData buildData,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(outputStream);
        Guard.NotNull(buildData);

        if (buildData.ForwardRoot is null)
            return CompilerErrors.EmptyFstRoot("Forward");

        if (buildData.LemmaRoot is null)
            return CompilerErrors.EmptyFstRoot("Lemma");

        Result<SerializedGraphArtifact> forwardResult = SerializeForwardGraph(buildData.ForwardRoot, progress: null, cancellationToken);
        if (forwardResult.IsFailure)
            return forwardResult.ToFailure<FstSerializedStats>();

        Result<SerializedGraphArtifact> lemmaResult = SerializeLemmaGraph(buildData.LemmaRoot, progress: null, cancellationToken);
        if (lemmaResult.IsFailure)
            return lemmaResult.ToFailure<FstSerializedStats>();

        return WriteFlatBinaryFromSerializedGraphs(
            outputStream,
            language,
            buildData,
            forwardResult.Value,
            lemmaResult.Value,
            progress: null,
            cancellationToken);
    }

    public Result<SerializedGraphArtifact> SerializeForwardGraph(
        FstNode<ForwardPayload> root,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(root);

        var nodeList = new List<FstNode<ForwardPayload>>();
        var nodeOffsets = new Dictionary<FstNode<ForwardPayload>, uint>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<FstNode<ForwardPayload>>();
        var sortBuffer = new FstArc<ForwardPayload>[FstFormatConstants.MaxNodeArcCount];
        stack.Push(root);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FstNode<ForwardPayload> node = stack.Pop();
            if (nodeOffsets.ContainsKey(node))
                continue;

            nodeOffsets[node] = 0;
            nodeList.Add(node);

            ReadOnlySpan<FstArc<ForwardPayload>> arcs = node.GetArcsSpan();
            if (arcs.Length == 0)
                continue;

            if (arcs.Length > FstFormatConstants.MaxNodeArcCount)
                return CompilerErrors.NodeArcLimitExceeded(arcs.Length, FstFormatConstants.MaxNodeArcCount);

            arcs.CopyTo(sortBuffer);
            Array.Sort(sortBuffer, 0, arcs.Length, ForwardArcComparer.Instance);

            for (int i = arcs.Length - 1; i >= 0; i--)
            {
                FstNode<ForwardPayload> target = sortBuffer[i].Target;
                if (!nodeOffsets.ContainsKey(target))
                    stack.Push(target);
            }
        }

        long currentOffset = 0;
        for (int i = 0; i < nodeList.Count; i++)
        {
            FstNode<ForwardPayload> node = nodeList[i];
            int arcCount = node.ArcCount;

            if (arcCount > FstFormatConstants.MaxNodeArcCount)
                return CompilerErrors.NodeArcLimitExceeded(arcCount, FstFormatConstants.MaxNodeArcCount);

            if (currentOffset > uint.MaxValue)
                return CompilerErrors.FstOffsetOverflow("Forward", currentOffset);

            nodeOffsets[node] = (uint)currentOffset;
            currentOffset += 2;

            if (node.IsFinal && node.Payload is not null)
            {
                if (node.Payload.RuleIds.Length > ushort.MaxValue)
                    return CompilerErrors.ForwardRuleListOverflow(node.Payload.RuleIds.Length, ushort.MaxValue);

                currentOffset += 3L + (node.Payload.RuleIds.Length * 2L);
            }

            currentOffset += (long)arcCount * FstFormatConstants.ForwardArcStrideBytes;
        }

        if (currentOffset > int.MaxValue)
            return CompilerErrors.FstOffsetOverflow("Forward", currentOffset);

        ReportProgress(progress, FstBuildPhase.SerializingForwardFst, 0, nodeList.Count);

        byte[] bytes = new byte[(int)currentOffset];
        int ptr = 0;

        for (int i = 0; i < nodeList.Count; i++)
        {
            if ((i & (ProgressNodeStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (i > 0)
                    ReportProgress(progress, FstBuildPhase.SerializingForwardFst, i, nodeList.Count);
            }

            FstNode<ForwardPayload> node = nodeList[i];
            ReadOnlySpan<FstArc<ForwardPayload>> arcs = node.GetArcsSpan();

            bool hasPayload = node.IsFinal && node.Payload is not null;
            var flags = (node.IsFinal ? FstNodeFlags.IsFinal : FstNodeFlags.None) |
                        (hasPayload ? FstNodeFlags.HasPayload : FstNodeFlags.None);

            bytes[ptr++] = (byte)flags;
            bytes[ptr++] = (byte)arcs.Length;

            if (hasPayload)
            {
                ForwardPayload payload = node.Payload!;
                bytes[ptr++] = payload.Frequency;
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), (ushort)payload.RuleIds.Length);
                ptr += 2;

                foreach (ushort ruleId in payload.RuleIds)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), ruleId);
                    ptr += 2;
                }
            }

            if (arcs.Length > 0)
            {
                arcs.CopyTo(sortBuffer);
                Array.Sort(sortBuffer, 0, arcs.Length, ForwardArcComparer.Instance);

                for (int a = 0; a < arcs.Length; a++)
                {
                    FstArc<ForwardPayload> arc = sortBuffer[a];
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), arc.Key);
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(ptr + 2, 4), nodeOffsets[arc.Target]);
                    ptr += FstFormatConstants.ForwardArcStrideBytes;
                }
            }
        }

        ReportProgress(progress, FstBuildPhase.SerializingForwardFst, nodeList.Count, nodeList.Count);
        return Result<SerializedGraphArtifact>.Ok(new SerializedGraphArtifact(bytes, nodeList.Count));
    }

    public Result<SerializedGraphArtifact> SerializeLemmaGraph(
        FstNode<LemmaPayload> root,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(root);
        root.FreezeArcs();

        var nodeList = new List<FstNode<LemmaPayload>>();
        var nodeOffsets = new Dictionary<FstNode<LemmaPayload>, uint>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<FstNode<LemmaPayload>>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FstNode<LemmaPayload> node = stack.Pop();
            if (nodeOffsets.ContainsKey(node))
                continue;

            node.FreezeArcs();
            nodeOffsets[node] = 0;
            nodeList.Add(node);

            ReadOnlySpan<FstArc<LemmaPayload>> arcs = node.GetArcsSpan();
            if (arcs.Length == 0)
                continue;

            // Frozen arcs are already sorted strictly ascending by char Key
            for (int i = arcs.Length - 1; i >= 0; i--)
            {
                FstNode<LemmaPayload> target = arcs[i].Target;
                if (!nodeOffsets.ContainsKey(target))
                    stack.Push(target);
            }
        }

        long currentOffset = 0;
        for (int i = 0; i < nodeList.Count; i++)
        {
            FstNode<LemmaPayload> node = nodeList[i];
            int arcCount = node.ArcCount;

            if (arcCount > FstFormatConstants.MaxNodeArcCount)
                return CompilerErrors.NodeArcLimitExceeded(arcCount, FstFormatConstants.MaxNodeArcCount);

            if (currentOffset > uint.MaxValue)
                return CompilerErrors.FstOffsetOverflow("Lemma", currentOffset);

            nodeOffsets[node] = (uint)currentOffset;
            currentOffset += 2;

            if (node.IsFinal && node.Payload is not null)
                currentOffset += 2;

            currentOffset += (long)arcCount * FstFormatConstants.LemmaArcStrideBytes;
        }

        if (currentOffset > int.MaxValue)
            return CompilerErrors.FstOffsetOverflow("Lemma", currentOffset);

        ReportProgress(progress, FstBuildPhase.SerializingLemmaFst, 0, nodeList.Count);

        byte[] bytes = new byte[(int)currentOffset];
        int ptr = 0;

        for (int i = 0; i < nodeList.Count; i++)
        {
            if ((i & (ProgressNodeStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (i > 0)
                    ReportProgress(progress, FstBuildPhase.SerializingLemmaFst, i, nodeList.Count);
            }

            FstNode<LemmaPayload> node = nodeList[i];
            ReadOnlySpan<FstArc<LemmaPayload>> arcs = node.GetArcsSpan();

            bool hasPayload = node.IsFinal && node.Payload is not null;
            var flags = (node.IsFinal ? FstNodeFlags.IsFinal : FstNodeFlags.None) |
                        (hasPayload ? FstNodeFlags.HasPayload : FstNodeFlags.None);

            bytes[ptr++] = (byte)flags;
            bytes[ptr++] = (byte)arcs.Length;

            if (hasPayload)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), node.Payload!.ParadigmId);
                ptr += 2;
            }

            for (int a = 0; a < arcs.Length; a++)
            {
                FstArc<LemmaPayload> arc = arcs[a];
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), arc.Key);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(ptr + 2, 4), nodeOffsets[arc.Target]);
                ptr += FstFormatConstants.LemmaArcStrideBytes;
            }
        }

        ReportProgress(progress, FstBuildPhase.SerializingLemmaFst, nodeList.Count, nodeList.Count);
        return Result<SerializedGraphArtifact>.Ok(new SerializedGraphArtifact(bytes, nodeList.Count));
    }

    public Result<FstSerializedStats> WriteFlatBinaryFromSerializedGraphs(
        Stream outputStream,
        LanguageCode language,
        FstSuffixDictionaryBuildData buildData,
        SerializedGraphArtifact forwardGraph,
        SerializedGraphArtifact lemmaGraph,
        IProgress<FstBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Guard.NotNull(outputStream);
        Guard.NotNull(buildData);

        if (!outputStream.CanWrite)
            return CompilerErrors.NonWritableStream();

        if (buildData.Rules.Count > FstFormatConstants.MaxRulesCount)
            return CompilerErrors.RuleLimitExceeded("forward", FstFormatConstants.MaxRulesCount);

        if (buildData.ReverseRules.Count > FstFormatConstants.MaxReverseRulesCount)
            return CompilerErrors.RuleLimitExceeded("reverse", FstFormatConstants.MaxReverseRulesCount);

        if (buildData.Paradigms.Count > FstFormatConstants.MaxParadigmsCount)
            return CompilerErrors.ParadigmLimitExceeded(FstFormatConstants.MaxParadigmsCount);

        byte[] forwardData = forwardGraph.Bytes;
        byte[] lemmaData = lemmaGraph.Bytes;
        string suffixPoolString = buildData.SuffixPool.ToString();
        byte[] suffixBytes = Encoding.UTF8.GetBytes(suffixPoolString);

        long estimatedCapacity =
            buildData.TagsBlob.Length +
            sizeof(uint) +
            suffixBytes.Length +
            ((buildData.Rules.Count + buildData.ReverseRules.Count) * FlatMorphologyRule.SerializedSizeBytes) +
            (buildData.Paradigms.Count * 8) +
            forwardData.Length +
            lemmaData.Length;

        int initialBufferCapacity = estimatedCapacity <= int.MaxValue ? (int)estimatedCapacity : 0;
        using var payloadStream = new MemoryStream(initialBufferCapacity);

        Result payloadResult = WritePayload(payloadStream, buildData, suffixBytes, forwardData, lemmaData, cancellationToken);
        if (payloadResult.IsFailure)
            return payloadResult.ToFailure<FstSerializedStats>();

        if (!payloadStream.TryGetBuffer(out ArraySegment<byte> payloadSegment))
            return CompilerErrors.IoFailure("FstSerialize", "Unable to access serialized payload memory buffer.");

        int payloadLength = checked((int)payloadStream.Length);
        ReadOnlySpan<byte> payloadSpan = payloadSegment.AsSpan(0, payloadLength);
        uint payloadCrc32 = Crc32.Compute(payloadSpan);

        var header = new FstBinaryHeaderV2(
            language.Value,
            buildData.EntryCount,
            buildData.LemmaCount,
            checked((uint)buildData.TagsBlob.Length),
            checked((uint)buildData.Rules.Count),
            checked((uint)buildData.ReverseRules.Count),
            checked((uint)buildData.Paradigms.Count),
            checked((uint)forwardData.Length),
            checked((uint)lemmaData.Length),
            payloadCrc32);

        try
        {
            ReportProgress(progress, FstBuildPhase.CompressingBinary, 0, payloadLength);

            using var deflateStream = new DeflateStream(outputStream, CompressionLevel.SmallestSize, leaveOpen: true);
            header.WriteTo(deflateStream);

            int written = 0;
            while (written < payloadLength)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int chunkLength = Math.Min(CompressionChunkBytes, payloadLength - written);
                deflateStream.Write(payloadSpan.Slice(written, chunkLength));
                written += chunkLength;

                ReportProgress(progress, FstBuildPhase.CompressingBinary, written, payloadLength);
            }
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure("FstDeflateWrite", ex.Message);
        }

        return Result<FstSerializedStats>.Ok(new FstSerializedStats(
            forwardData.Length,
            lemmaData.Length,
            payloadCrc32,
            forwardGraph.NodeCount,
            lemmaGraph.NodeCount));
    }

    private static Result WritePayload(
        MemoryStream payloadStream,
        FstSuffixDictionaryBuildData buildData,
        byte[] suffixBytes,
        byte[] forwardData,
        byte[] lemmaData,
        CancellationToken cancellationToken)
    {
        Span<byte> uintBuffer = stackalloc byte[4];
        Span<byte> ushortBuffer = stackalloc byte[2];
        Span<byte> ruleBuffer = stackalloc byte[FlatMorphologyRule.SerializedSizeBytes];

        payloadStream.Write(buildData.TagsBlob);

        BinaryPrimitives.WriteUInt32LittleEndian(uintBuffer, checked((uint)suffixBytes.Length));
        payloadStream.Write(uintBuffer);
        payloadStream.Write(suffixBytes);

        for (int i = 0; i < buildData.Rules.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            buildData.Rules[i].WriteTo(ruleBuffer);
            payloadStream.Write(ruleBuffer);
        }

        for (int i = 0; i < buildData.ReverseRules.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            buildData.ReverseRules[i].WriteTo(ruleBuffer);
            payloadStream.Write(ruleBuffer);
        }

        for (int i = 0; i < buildData.Paradigms.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ushort[] paradigm = buildData.Paradigms[i];
            if (paradigm.Length > ushort.MaxValue)
                return CompilerErrors.ParadigmRuleListOverflow(paradigm.Length, ushort.MaxValue);

            BinaryPrimitives.WriteUInt16LittleEndian(ushortBuffer, (ushort)paradigm.Length);
            payloadStream.Write(ushortBuffer);

            for (int j = 0; j < paradigm.Length; j++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(ushortBuffer, paradigm[j]);
                payloadStream.Write(ushortBuffer);
            }
        }

        payloadStream.Write(forwardData);
        payloadStream.Write(lemmaData);
        return Result.Ok();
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

    private sealed class ForwardArcComparer : IComparer<FstArc<ForwardPayload>>
    {
        public static ForwardArcComparer Instance { get; } = new();

        public int Compare(FstArc<ForwardPayload> a, FstArc<ForwardPayload> b)
        {
            int freqCmp = b.Target.MaxFrequencyInSubtree.CompareTo(a.Target.MaxFrequencyInSubtree);
            return freqCmp != 0 ? freqCmp : a.Key.CompareTo(b.Key);
        }
    }
}
