using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Identity;
using Pero.Formats.Dictionary;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class FstSerializerTests
{
    private readonly FstSerializer _serializer = new();

    [Fact]
    public void WriteFlatBinary_WhenRootsMissing_ReturnsEmptyFstRootError()
    {
        var data = new FstSuffixDictionaryBuildData();
        using var outStream = new MemoryStream();

        _serializer.WriteFlatBinary(outStream, LanguageCode.UkUa, data)
            .AssertFailure(ErrorType.Format, "Compiler.EmptyFstRoot");

        data.ForwardRoot = new FstNode<ForwardPayload>();
        _serializer.WriteFlatBinary(outStream, LanguageCode.UkUa, data)
            .AssertFailure(ErrorType.Format, "Compiler.EmptyFstRoot");
    }

    [Fact]
    public void SerializeForwardGraph_OrdersOutgoingArcsByDescendingSubtreeMaxFrequency()
    {
        var lowFreqLeaf = new FstNode<ForwardPayload>
        {
            IsFinal = true,
            Payload = new ForwardPayload(5, [0]),
            MaxFrequencyInSubtree = 5
        };
        var highFreqLeaf = new FstNode<ForwardPayload>
        {
            IsFinal = true,
            Payload = new ForwardPayload(30, [0]),
            MaxFrequencyInSubtree = 30
        };
        lowFreqLeaf.FreezeArcs();
        highFreqLeaf.FreezeArcs();

        var root = new FstNode<ForwardPayload> { MaxFrequencyInSubtree = 30 };
        root.SetOrAppendArc('а', lowFreqLeaf);
        root.SetOrAppendArc('я', highFreqLeaf);
        root.FreezeArcs();

        SerializedGraphArtifact artifact = _serializer.SerializeForwardGraph(root).AssertSuccess();

        artifact.NodeCount.Should().Be(3);

        // Root has 2-byte header (flags=0, arcCount=2) followed by 6-byte arcs sorted by frequency
        char firstSerializedArcChar = (char)BinaryPrimitives.ReadUInt16LittleEndian(artifact.Bytes.AsSpan(2, 2));
        char secondSerializedArcChar = (char)BinaryPrimitives.ReadUInt16LittleEndian(artifact.Bytes.AsSpan(8, 2));

        firstSerializedArcChar.Should().Be('я');
        secondSerializedArcChar.Should().Be('а');
    }

    [Fact]
    public void SerializeForwardAndLemmaGraphs_EnforceNodeArcLimitAndRuleListLimits()
    {
        var dummyForwardLeaf = new FstNode<ForwardPayload> { IsFinal = true, Payload = new ForwardPayload(1, [0]) };
        dummyForwardLeaf.FreezeArcs();

        var crowdedForwardRoot = new FstNode<ForwardPayload>();
        for (int i = 0; i <= FstFormatConstants.MaxNodeArcCount; i++)
            crowdedForwardRoot.SetOrAppendArc((char)(0x0100 + i), dummyForwardLeaf);

        _serializer.SerializeForwardGraph(crowdedForwardRoot)
            .AssertFailure(ErrorType.Format, "Compiler.NodeArcLimitExceeded");

        var excessiveRulesRoot = new FstNode<ForwardPayload>
        {
            IsFinal = true,
            Payload = new ForwardPayload(10, new ushort[ushort.MaxValue + 1])
        };
        excessiveRulesRoot.FreezeArcs();

        _serializer.SerializeForwardGraph(excessiveRulesRoot)
            .AssertFailure(ErrorType.Format, "Compiler.ForwardRuleListOverflow");

        var dummyLemmaLeaf = new FstNode<LemmaPayload> { IsFinal = true, Payload = new LemmaPayload(0) };
        dummyLemmaLeaf.FreezeArcs();

        var crowdedLemmaRoot = new FstNode<LemmaPayload>();
        for (int i = 0; i <= FstFormatConstants.MaxNodeArcCount; i++)
            crowdedLemmaRoot.SetOrAppendArc((char)(0x0100 + i), dummyLemmaLeaf);

        _serializer.SerializeLemmaGraph(crowdedLemmaRoot)
            .AssertFailure(ErrorType.Format, "Compiler.NodeArcLimitExceeded");
    }

    [Fact]
    public void WriteFlatBinaryFromSerializedGraphs_ValidatesStreamLimitsIoAndEmitsChunkProgress()
    {
        var dummyGraph = new SerializedGraphArtifact([0, 0], 1);

        using (var nonWritable = new NonWritableStream())
        {
            _serializer.WriteFlatBinaryFromSerializedGraphs(
                nonWritable,
                LanguageCode.UkUa,
                new FstSuffixDictionaryBuildData(),
                dummyGraph,
                dummyGraph)
                .AssertFailure(ErrorType.Validation, "Compiler.NonWritableStream");
        }

        // Forward rules overflow
        var overForwardRules = new FstSuffixDictionaryBuildData();
        for (int i = 0; i <= FstFormatConstants.MaxRulesCount; i++)
            overForwardRules.Rules.Add(default);

        using (var ms = new MemoryStream())
        {
            _serializer.WriteFlatBinaryFromSerializedGraphs(ms, LanguageCode.UkUa, overForwardRules, dummyGraph, dummyGraph)
                .AssertFailure(ErrorType.Format, "Compiler.RuleLimitExceeded");
        }

        // Reverse rules overflow
        var overReverseRules = new FstSuffixDictionaryBuildData();
        for (int i = 0; i <= FstFormatConstants.MaxReverseRulesCount; i++)
            overReverseRules.ReverseRules.Add(default);

        using (var ms = new MemoryStream())
        {
            _serializer.WriteFlatBinaryFromSerializedGraphs(ms, LanguageCode.UkUa, overReverseRules, dummyGraph, dummyGraph)
                .AssertFailure(ErrorType.Format, "Compiler.RuleLimitExceeded");
        }

        // Paradigm count overflow
        var overParadigms = new FstSuffixDictionaryBuildData();
        for (int i = 0; i <= FstFormatConstants.MaxParadigmsCount; i++)
            overParadigms.Paradigms.Add([]);

        using (var ms = new MemoryStream())
        {
            _serializer.WriteFlatBinaryFromSerializedGraphs(ms, LanguageCode.UkUa, overParadigms, dummyGraph, dummyGraph)
                .AssertFailure(ErrorType.Format, "Compiler.ParadigmLimitExceeded");
        }

        // Single paradigm rule list overflow
        var oversizedParadigmEntry = new FstSuffixDictionaryBuildData();
        oversizedParadigmEntry.Paradigms.Add(new ushort[ushort.MaxValue + 1]);

        using (var ms = new MemoryStream())
        {
            _serializer.WriteFlatBinaryFromSerializedGraphs(ms, LanguageCode.UkUa, oversizedParadigmEntry, dummyGraph, dummyGraph)
                .AssertFailure(ErrorType.Format, "Compiler.ParadigmRuleListOverflow");
        }

        // Multi-chunk CompressingBinary progress (> 128 KB payload)
        var largeData = new FstSuffixDictionaryBuildData
        {
            TagsBlob = new byte[150_000],
            EntryCount = 1,
            LemmaCount = 1
        };
        var progress = new RecordingProgress<FstBuildProgress>();
        using (var output = new MemoryStream())
        {
            FstSerializedStats stats = _serializer.WriteFlatBinaryFromSerializedGraphs(
                output,
                LanguageCode.UkUa,
                largeData,
                dummyGraph,
                dummyGraph,
                progress).AssertSuccess();

            stats.PayloadCrc32.Should().NotBe(0u);
            progress.Reports.Count(static p => p.Phase == FstBuildPhase.CompressingBinary).Should().BeGreaterThanOrEqualTo(3);
        }

        // IO failure handling
        using (var throwingStream = new ThrowingWriteStream())
        {
            _serializer.WriteFlatBinaryFromSerializedGraphs(
                throwingStream,
                LanguageCode.UkUa,
                new FstSuffixDictionaryBuildData(),
                dummyGraph,
                dummyGraph)
                .AssertFailure(ErrorType.ResourceUnavailable, "Compiler.IoFailure");
        }
    }

    [Fact]
    public void SerializeAndWrite_WhenCancelled_ThrowsOperationCanceledException()
    {
        var leaf = new FstNode<ForwardPayload> { IsFinal = true, Payload = new ForwardPayload(1, [0]) };
        leaf.FreezeArcs();
        var root = new FstNode<ForwardPayload>();
        root.SetOrAppendArc('а', leaf);
        root.FreezeArcs();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        ((Action)(() => _serializer.SerializeForwardGraph(root, null, cts.Token)))
            .Should().ThrowExactly<OperationCanceledException>();
    }
}
