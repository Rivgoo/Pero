using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Pero.Formats.Dictionary;

namespace Pero.Engine.Data.Fst;

/// <summary>
/// Single encapsulated binary FST reader shared across lexicon lookups, paradigm generation, and fuzzy DFS traversal.
/// Guarantees structural bounds safety without exposing raw automaton buffers.
/// </summary>
internal sealed class FstAutomatonReader
{
    private readonly byte[] _forwardFst;
    private readonly byte[] _lemmaFst;

    public FstAutomatonReader(byte[] forwardFst, byte[] lemmaFst)
    {
        ArgumentNullException.ThrowIfNull(forwardFst);
        ArgumentNullException.ThrowIfNull(lemmaFst);

        _forwardFst = forwardFst;
        _lemmaFst = lemmaFst;
    }

    public bool IsForwardEmpty => _forwardFst.Length == 0;
    public bool IsLemmaEmpty => _lemmaFst.Length == 0;

    public bool ValidateStructure(
        int forwardRulesCount,
        int paradigmsCount,
        [NotNullWhen(false)] out string? failureReason)
    {
        if (!ValidateForwardGraph(forwardRulesCount, out failureReason))
            return false;

        if (!ValidateLemmaGraph(paradigmsCount, out failureReason))
            return false;

        failureReason = null;
        return true;
    }

    public bool TryFindFinalForwardNode(ReadOnlySpan<char> word, out int payloadOffset)
    {
        payloadOffset = 0;
        if (_forwardFst.Length < 2)
            return false;

        int currentOffset = 0;
        foreach (char targetChar in word)
        {
            if (!TryAdvanceForwardArc(currentOffset, targetChar, out int nextOffset))
                return false;

            currentOffset = nextOffset;
        }

        if ((uint)(currentOffset + 1) >= (uint)_forwardFst.Length)
            return false;

        var finalFlags = (FstNodeFlags)_forwardFst[currentOffset];
        if ((finalFlags & (FstNodeFlags.IsFinal | FstNodeFlags.HasPayload)) != (FstNodeFlags.IsFinal | FstNodeFlags.HasPayload))
            return false;

        payloadOffset = currentOffset + 2;
        return (uint)(payloadOffset + 3) <= (uint)_forwardFst.Length;
    }

    public bool TryReadForwardPayload(
        int payloadOffset,
        out byte frequency,
        out int ruleIdsOffset,
        out ushort ruleCount)
    {
        frequency = 0;
        ruleIdsOffset = 0;
        ruleCount = 0;

        if ((uint)(payloadOffset + 3) > (uint)_forwardFst.Length)
            return false;

        frequency = _forwardFst[payloadOffset];
        ruleCount = BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(payloadOffset + 1, 2));
        ruleIdsOffset = payloadOffset + 3;

        return (uint)(ruleIdsOffset + (ruleCount * 2)) <= (uint)_forwardFst.Length;
    }

    public ushort ReadForwardRuleId(int ruleIdsOffset, int index) =>
        BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(ruleIdsOffset + (index * 2), 2));

    public bool TryReadForwardNodeForFuzzy(
        int nodeOffset,
        out bool isFinalWithPayload,
        out int payloadOffset,
        out int arcsOffset,
        out byte arcCount)
    {
        isFinalWithPayload = false;
        payloadOffset = 0;
        arcsOffset = 0;
        arcCount = 0;

        if ((uint)(nodeOffset + 2) > (uint)_forwardFst.Length)
            return false;

        var flags = (FstNodeFlags)_forwardFst[nodeOffset];
        arcCount = _forwardFst[nodeOffset + 1];
        int ptr = nodeOffset + 2;

        if ((flags & FstNodeFlags.HasPayload) != 0)
        {
            if ((uint)(ptr + 3) > (uint)_forwardFst.Length)
                return false;

            isFinalWithPayload = (flags & FstNodeFlags.IsFinal) != 0;
            payloadOffset = ptr;

            ushort ruleCount = BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(ptr + 1, 2));
            ptr += 3 + (ruleCount * 2);
        }

        arcsOffset = ptr;
        return (uint)(arcsOffset + (arcCount * FstFormatConstants.ForwardArcStrideBytes)) <= (uint)_forwardFst.Length;
    }

    public void ReadForwardArc(int arcsOffset, int arcIndex, out char transitionChar, out int nextNodeOffset)
    {
        int offset = arcsOffset + (arcIndex * FstFormatConstants.ForwardArcStrideBytes);
        transitionChar = (char)BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(offset, 2));
        uint rawNext = BinaryPrimitives.ReadUInt32LittleEndian(_forwardFst.AsSpan(offset + 2, 4));
        nextNodeOffset = rawNext <= int.MaxValue ? (int)rawNext : -1;
    }

    public bool TryFindParadigmId(ReadOnlySpan<char> lemma, out ushort paradigmId)
    {
        paradigmId = 0;
        if (_lemmaFst.Length < 2)
            return false;

        int currentOffset = 0;
        foreach (char targetChar in lemma)
        {
            if (!TryAdvanceLemmaArc(currentOffset, targetChar, out int nextOffset))
                return false;

            currentOffset = nextOffset;
        }

        if ((uint)(currentOffset + 4) > (uint)_lemmaFst.Length)
            return false;

        var finalFlags = (FstNodeFlags)_lemmaFst[currentOffset];
        if ((finalFlags & (FstNodeFlags.IsFinal | FstNodeFlags.HasPayload)) != (FstNodeFlags.IsFinal | FstNodeFlags.HasPayload))
            return false;

        paradigmId = BinaryPrimitives.ReadUInt16LittleEndian(_lemmaFst.AsSpan(currentOffset + 2, 2));
        return true;
    }

    private bool TryAdvanceForwardArc(int nodeOffset, char targetChar, out int nextOffset)
    {
        nextOffset = 0;
        if ((uint)(nodeOffset + 2) > (uint)_forwardFst.Length)
            return false;

        var flags = (FstNodeFlags)_forwardFst[nodeOffset];
        byte arcCount = _forwardFst[nodeOffset + 1];
        int ptr = nodeOffset + 2;

        if ((flags & FstNodeFlags.HasPayload) != 0)
        {
            if ((uint)(ptr + 3) > (uint)_forwardFst.Length)
                return false;

            ushort ruleCount = BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(ptr + 1, 2));
            ptr += 3 + (ruleCount * 2);
        }

        if ((uint)(ptr + (arcCount * FstFormatConstants.ForwardArcStrideBytes)) > (uint)_forwardFst.Length)
            return false;

        for (int i = 0; i < arcCount; i++)
        {
            char transitionChar = (char)BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(ptr, 2));
            if (transitionChar == targetChar)
            {
                uint rawNext = BinaryPrimitives.ReadUInt32LittleEndian(_forwardFst.AsSpan(ptr + 2, 4));
                if (rawNext >= (uint)_forwardFst.Length)
                    return false;

                nextOffset = (int)rawNext;
                return true;
            }

            ptr += FstFormatConstants.ForwardArcStrideBytes;
        }

        return false;
    }

    private bool TryAdvanceLemmaArc(int nodeOffset, char targetChar, out int nextOffset)
    {
        nextOffset = 0;
        if ((uint)(nodeOffset + 2) > (uint)_lemmaFst.Length)
            return false;

        var flags = (FstNodeFlags)_lemmaFst[nodeOffset];
        byte arcCount = _lemmaFst[nodeOffset + 1];
        int ptr = nodeOffset + 2;

        if ((flags & FstNodeFlags.HasPayload) != 0)
            ptr += 2;

        if ((uint)(ptr + (arcCount * FstFormatConstants.LemmaArcStrideBytes)) > (uint)_lemmaFst.Length)
            return false;

        for (int i = 0; i < arcCount; i++)
        {
            char transitionChar = (char)BinaryPrimitives.ReadUInt16LittleEndian(_lemmaFst.AsSpan(ptr, 2));
            if (transitionChar == targetChar)
            {
                uint rawNext = BinaryPrimitives.ReadUInt32LittleEndian(_lemmaFst.AsSpan(ptr + 2, 4));
                if (rawNext >= (uint)_lemmaFst.Length)
                    return false;

                nextOffset = (int)rawNext;
                return true;
            }

            ptr += FstFormatConstants.LemmaArcStrideBytes;
        }

        return false;
    }

    private bool ValidateForwardGraph(int forwardRulesCount, [NotNullWhen(false)] out string? failureReason)
    {
        int offset = 0;
        while (offset < _forwardFst.Length)
        {
            if (offset + 2 > _forwardFst.Length)
            {
                failureReason = $"Truncated forward FST node header at offset {offset}.";
                return false;
            }

            var flags = (FstNodeFlags)_forwardFst[offset];
            byte arcCount = _forwardFst[offset + 1];
            offset += 2;

            if ((flags & FstNodeFlags.HasPayload) != 0)
            {
                if (offset + 3 > _forwardFst.Length)
                {
                    failureReason = $"Truncated forward FST payload header at offset {offset}.";
                    return false;
                }

                ushort ruleCount = BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(offset + 1, 2));
                offset += 3;

                if (offset + (ruleCount * 2) > _forwardFst.Length)
                {
                    failureReason = $"Forward FST rule list overflows buffer at offset {offset}.";
                    return false;
                }

                for (int i = 0; i < ruleCount; i++)
                {
                    ushort ruleId = BinaryPrimitives.ReadUInt16LittleEndian(_forwardFst.AsSpan(offset + (i * 2), 2));
                    if (ruleId >= forwardRulesCount)
                    {
                        failureReason = $"Forward FST references out-of-range rule ID {ruleId}.";
                        return false;
                    }
                }

                offset += ruleCount * 2;
            }

            int arcsBytes = arcCount * FstFormatConstants.ForwardArcStrideBytes;
            if (offset + arcsBytes > _forwardFst.Length)
            {
                failureReason = $"Forward FST arc list overflows buffer at offset {offset}.";
                return false;
            }

            for (int i = 0; i < arcCount; i++)
            {
                uint targetOffset = BinaryPrimitives.ReadUInt32LittleEndian(_forwardFst.AsSpan(offset + (i * 6) + 2, 4));
                if (targetOffset >= (uint)_forwardFst.Length)
                {
                    failureReason = $"Forward FST arc points past end of buffer ({targetOffset} >= {_forwardFst.Length}).";
                    return false;
                }
            }

            offset += arcsBytes;
        }

        failureReason = null;
        return true;
    }

    private bool ValidateLemmaGraph(int paradigmsCount, [NotNullWhen(false)] out string? failureReason)
    {
        int offset = 0;
        while (offset < _lemmaFst.Length)
        {
            if (offset + 2 > _lemmaFst.Length)
            {
                failureReason = $"Truncated lemma FST node header at offset {offset}.";
                return false;
            }

            var flags = (FstNodeFlags)_lemmaFst[offset];
            byte arcCount = _lemmaFst[offset + 1];
            offset += 2;

            if ((flags & FstNodeFlags.HasPayload) != 0)
            {
                if (offset + 2 > _lemmaFst.Length)
                {
                    failureReason = $"Truncated lemma FST paradigm payload at offset {offset}.";
                    return false;
                }

                ushort paradigmId = BinaryPrimitives.ReadUInt16LittleEndian(_lemmaFst.AsSpan(offset, 2));
                if (paradigmId >= paradigmsCount)
                {
                    failureReason = $"Lemma FST references out-of-range paradigm ID {paradigmId}.";
                    return false;
                }

                offset += 2;
            }

            int arcsBytes = arcCount * FstFormatConstants.LemmaArcStrideBytes;
            if (offset + arcsBytes > _lemmaFst.Length)
            {
                failureReason = $"Lemma FST arc list overflows buffer at offset {offset}.";
                return false;
            }

            for (int i = 0; i < arcCount; i++)
            {
                uint targetOffset = BinaryPrimitives.ReadUInt32LittleEndian(_lemmaFst.AsSpan(offset + (i * 6) + 2, 4));
                if (targetOffset >= (uint)_lemmaFst.Length)
                {
                    failureReason = $"Lemma FST arc points past end of buffer ({targetOffset} >= {_lemmaFst.Length}).";
                    return false;
                }
            }

            offset += arcsBytes;
        }

        failureReason = null;
        return true;
    }
}
