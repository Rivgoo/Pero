using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;
using Pero.Core.Pipeline;
using Pero.Core.Resources;
using Pero.Core.Text;
using Pero.Engine.Data.Fst;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Observability;
using Pero.Engine.Pipeline;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.SymSpell;
using Pero.Formats.Checksums;
using Pero.Formats.Dictionary;
using Pero.Languages.Uk_UA;
using Pero.Languages.Uk_UA.Components;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Spelling;
using Pero.Languages.Uk_UA.Components.Spelling.Heuristics;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Dictionaries.Fuzzy;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Languages.Uk_UA.Components.Spelling;

public sealed class UkrainianSpellCheckerUnitTests
{
    [Fact]
    public async Task Check_RespectsDisabledRulesClaimedSpansNonNativeTokensUserLexiconAndTraceBreakdown()
    {
        FstMorphologicalLexicon<UkMorphologyTag> baseLexicon = BuildTinyUkFstLexicon(
            ("книга", 28),
            ("комп'ютер", 24));
        var composite = new CompositeLexicon<UkMorphologyTag>(baseLexicon);

        (SafePenaltyMatrix penalty, ArtifactsProfile artifacts) = await LoadUkProfilesAsync();

        var fuzzy = new ThreadSafeFuzzyMatcher<UkMorphologyTag>(baseLexicon, penalty, new FuzzySearchOptions(maxResults: 3));
        var symSpell = new VirtualSymSpellEngine<UkMorphologyTag>(composite, penalty);
        var ranker = new LogLinearCandidateRanker<UkMorphologyTag>(NgramLanguageModel.Empty(LanguageCode.UkUa));
        ISpellingHeuristic[] heuristics = [new ApostropheHeuristic()];

        var checker = new UkrainianSpellChecker(composite, fuzzy, symSpell, ranker, heuristics, artifacts);

        var enricher = new UkrainianMorphologyEnricher(composite, []);
        var tokens = new Token[]
        {
            new("кнга", "кнга", TokenKind.Word, new TextSpan(0, 4)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(4, 1)),
            new("SQL", "sql", TokenKind.Word, new TextSpan(5, 3)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(8, 1)),
            new("ЮзерВорд", "юзерворд", TokenKind.Word, new TextSpan(9, 8)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(17, 1)),
            new("клеймд", "клеймд", TokenKind.Word, new TextSpan(18, 6)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(24, 1)),
            new("абракадабра", "абракадабра", TokenKind.Word, new TextSpan(25, 11))
        };

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens("кнга SQL ЮзерВорд клеймд абракадабра", tokens);
        var userLex = new InMemoryUserLexicon();
        userLex.Add("ЮзерВорд");
        enricher.Enrich(doc, userLex);

        // 1. Inspection mode with claimed span + all rules active
        var ctxInspect = new AnalysisExecutionContext(
            doc.SourceText,
            AnalysisProfile.Default,
            userLex,
            UkrainianRuleCatalog.RulesById,
            NullTelemetryCollector.Instance,
            NullPeroLogger.Instance,
            isInspectionMode: true,
            CancellationToken.None)
        {
            NullableDocument = doc
        };
        ctxInspect.Collector.ClaimSpan(doc.Tokens[6].Span); // Claim "клеймд"
        ctxInspect.PublishClaimLayer();

        checker.Check(doc, ctxInspect, ctxInspect.Collector);

        ctxInspect.RawDiagnostics.Should().HaveCount(2);
        ctxInspect.RawDiagnostics[0].RuleId.Should().Be(UkrainianRuleCatalog.SpellingErrorId);
        ctxInspect.RawDiagnostics[0].Severity.Should().Be(DiagnosticSeverity.Error);
        ctxInspect.RawDiagnostics[0].Fixes[0].Edits[0].ReplacementText.Should().Be("книга");
        ctxInspect.RawDiagnostics[1].RuleId.Should().Be(UkrainianRuleCatalog.SpellingUnknownWordId);
        ctxInspect.RawDiagnostics[1].Severity.Should().Be(DiagnosticSeverity.Warning);

        ctxInspect.SpellCheckTraces.Should().Contain(t => t.Word == "клеймд" && t.SkippedAsClaimed);
        ctxInspect.SpellCheckTraces.Should().Contain(t => t.Word == "SQL" && t.SkippedAsNonNative);
        ctxInspect.SpellCheckTraces.Should().Contain(t => t.Word == "кнга" && t.Candidates.Count > 0);

        // 2. Disabled UK_UA_SPELLING_ERROR -> keeps only UK_UA_SPELLING_UNKNOWN_WORD
        var noSpellingErrProfile = new AnalysisProfile(disabledRules: new HashSet<RuleId> { UkrainianRuleCatalog.SpellingErrorId });
        var ctxNoErr = new AnalysisExecutionContext(
            doc.SourceText, noSpellingErrProfile, userLex, UkrainianRuleCatalog.RulesById,
            NullTelemetryCollector.Instance, NullPeroLogger.Instance, false, CancellationToken.None)
        {
            NullableDocument = doc
        };
        checker.Check(doc, ctxNoErr, ctxNoErr.Collector);
        ctxNoErr.RawDiagnostics.Should().ContainSingle().Which.RuleId.Should().Be(UkrainianRuleCatalog.SpellingUnknownWordId);

        // 3. Disabled BOTH spelling rules -> zero emissions
        var noSpellingProfile = new AnalysisProfile(disabledRules: new HashSet<RuleId>
        {
            UkrainianRuleCatalog.SpellingErrorId,
            UkrainianRuleCatalog.SpellingUnknownWordId
        });
        var ctxNone = new AnalysisExecutionContext(
            doc.SourceText, noSpellingProfile, userLex, UkrainianRuleCatalog.RulesById,
            NullTelemetryCollector.Instance, NullPeroLogger.Instance, false, CancellationToken.None)
        {
            NullableDocument = doc
        };
        checker.Check(doc, ctxNone, ctxNone.Collector);
        ctxNone.RawDiagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task Check_PreservesApostropheStyleMatchesCasingAndHonorsDeepFuzzyOption()
    {
        FstMorphologicalLexicon<UkMorphologyTag> baseLexicon = BuildTinyUkFstLexicon(
            ("комп'ютер", 26),
            ("книга", 28));
        var composite = new CompositeLexicon<UkMorphologyTag>(baseLexicon);
        (SafePenaltyMatrix penalty, ArtifactsProfile artifacts) = await LoadUkProfilesAsync();

        var checker = new UkrainianSpellChecker(
            composite,
            new ThreadSafeFuzzyMatcher<UkMorphologyTag>(baseLexicon, penalty),
            new VirtualSymSpellEngine<UkMorphologyTag>(composite, penalty),
            new LogLinearCandidateRanker<UkMorphologyTag>(NgramLanguageModel.Empty(LanguageCode.UkUa)),
            [new ApostropheHeuristic()],
            artifacts);

        Token[] tokens =
        [
            new("Комп’ютер", "комп’ютер", TokenKind.Word, new TextSpan(0, 9)), // wrong? wait "Комп’ютир" -> typo with curly apostrophe
        ];
        tokens =
        [
            new("Комп’ютир", "комп’ютир", TokenKind.Word, new TextSpan(0, 9)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(9, 1)),
            new("КНГА", "кнга", TokenKind.Word, new TextSpan(10, 4)),
            new(" ", " ", TokenKind.Whitespace, new TextSpan(14, 1)),
            new("кнниа", "кнниа", TokenKind.Word, new TextSpan(15, 5))
        ];

        AnalyzedDocument doc = TestDocumentFactory.FromSingleSentenceTokens("Комп’ютир КНГА кнниа", tokens);
        var noDeepFuzzyProfile = new AnalysisProfile(languageOptions: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["enableDeepFuzzy"] = "false"
        });

        var ctx = new AnalysisExecutionContext(
            doc.SourceText, noDeepFuzzyProfile, null, UkrainianRuleCatalog.RulesById,
            NullTelemetryCollector.Instance, NullPeroLogger.Instance, false, CancellationToken.None)
        {
            NullableDocument = doc
        };

        checker.Check(doc, ctx, ctx.Collector);

        ctx.RawDiagnostics[0].Fixes[0].Edits[0].ReplacementText.Should().Be("Комп’ютер");
        ctx.RawDiagnostics[1].Fixes[0].Edits[0].ReplacementText.Should().Be("КНИГА");
        ctx.RawDiagnostics[2].RuleId.Should().Be(UkrainianRuleCatalog.SpellingUnknownWordId, "deep fuzzy disabled -> >1-edit typo is unknown");
    }

    private static async Task<(SafePenaltyMatrix Penalty, ArtifactsProfile Artifacts)> LoadUkProfilesAsync()
    {
        IResourceProvider provider = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        await using Stream? penStream = await provider.OpenReadAsync("penalty_matrix.json");
        PenaltyMatrixAssetDto penDto = (await JsonSerializer.DeserializeAsync(penStream!, UkAssetsJsonContext.Default.PenaltyMatrixAssetDto))!;
        SafePenaltyMatrix penalty = UkrainianPenaltyMatrixFactory.CreateFromDto(penDto).AssertSuccess();

        await using Stream? artStream = await provider.OpenReadAsync("artifacts.json");
        ArtifactsAssetDto artDto = (await JsonSerializer.DeserializeAsync(artStream!, UkAssetsJsonContext.Default.ArtifactsAssetDto))!;
        ArtifactsProfile artifacts = ArtifactsProfile.FromDto(artDto).AssertSuccess();

        return (penalty, artifacts);
    }

    private static FstMorphologicalLexicon<UkMorphologyTag> BuildTinyUkFstLexicon(params (string Word, byte Frequency)[] entries)
    {
        byte[] tagsBlob = new byte[10]; // 1 generic Noun tag (all zeros except POS=Noun)
        tagsBlob[0] = (byte)PartOfSpeech.Noun;

        var ruleBuf = new byte[FlatMorphologyRule.SerializedSizeBytes];
        new FlatMorphologyRule(0, 0, 0, 0).WriteTo(ruleBuf);

        var sorted = entries.OrderBy(static e => e.Word, StringComparer.Ordinal).ToArray();
        byte[] forwardFst = BuildForwardFst(sorted);
        byte[] lemmaFst = BuildLemmaFst(sorted);

        using var payloadStream = new MemoryStream();
        Span<byte> u32 = stackalloc byte[4];
        Span<byte> u16 = stackalloc byte[2];

        payloadStream.Write(tagsBlob);
        BinaryPrimitives.WriteUInt32LittleEndian(u32, 0u);
        payloadStream.Write(u32); // suffixPool len = 0
        payloadStream.Write(ruleBuf); // 1 forward rule
        payloadStream.Write(ruleBuf); // 1 reverse rule

        for (int i = 0; i < sorted.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(u16, 1);
            payloadStream.Write(u16);
            BinaryPrimitives.WriteUInt16LittleEndian(u16, 0);
            payloadStream.Write(u16);
        }

        payloadStream.Write(forwardFst);
        payloadStream.Write(lemmaFst);

        byte[] payload = payloadStream.ToArray();
        uint crc = Crc32.Compute(payload);

        var header = new FstBinaryHeaderV2(
            LanguageCode.UkUa.Value,
            (uint)sorted.Length,
            (uint)sorted.Length,
            (uint)tagsBlob.Length,
            1u,
            1u,
            (uint)sorted.Length,
            (uint)forwardFst.Length,
            (uint)lemmaFst.Length,
            crc);

        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            header.WriteTo(deflate);
            deflate.Write(payload);
        }

        compressed.Position = 0;
        return FstMorphologicalLexicon.Load(compressed, new UkMorphologyDecoder(), LanguageCode.UkUa).AssertSuccess();
    }

    private static byte[] BuildForwardFst((string Word, byte Frequency)[] entries)
    {
        var nodes = new List<TinyNode> { new() };
        foreach ((string word, byte freq) in entries)
        {
            int curr = 0;
            foreach (char ch in word)
            {
                if (!nodes[curr].Children.TryGetValue(ch, out int next))
                {
                    next = nodes.Count;
                    nodes.Add(new TinyNode());
                    nodes[curr].Children[ch] = next;
                }
                curr = next;
            }
            nodes[curr].IsFinal = true;
            nodes[curr].Freq = freq;
        }

        var offsets = new uint[nodes.Count];
        uint ptr = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            offsets[i] = ptr;
            ptr += 2;
            if (nodes[i].IsFinal)
                ptr += 5; // freq(1) + ruleCount(2) + ruleId(2)
            ptr += (uint)nodes[i].Children.Count * FstFormatConstants.ForwardArcStrideBytes;
        }

        byte[] bytes = new byte[ptr];
        int w = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            TinyNode n = nodes[i];
            bytes[w++] = (byte)(n.IsFinal ? FstNodeFlags.IsFinal | FstNodeFlags.HasPayload : FstNodeFlags.None);
            bytes[w++] = (byte)n.Children.Count;

            if (n.IsFinal)
            {
                bytes[w++] = n.Freq;
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(w, 2), 1);
                w += 2;
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(w, 2), 0);
                w += 2;
            }

            foreach ((char ch, int childIdx) in n.Children)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(w, 2), ch);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(w + 2, 4), offsets[childIdx]);
                w += FstFormatConstants.ForwardArcStrideBytes;
            }
        }

        return bytes;
    }

    private static byte[] BuildLemmaFst((string Word, byte Frequency)[] entries)
    {
        var nodes = new List<TinyNode> { new() };
        for (ushort p = 0; p < entries.Length; p++)
        {
            int curr = 0;
            foreach (char ch in entries[p].Word)
            {
                if (!nodes[curr].Children.TryGetValue(ch, out int next))
                {
                    next = nodes.Count;
                    nodes.Add(new TinyNode());
                    nodes[curr].Children[ch] = next;
                }
                curr = next;
            }
            nodes[curr].IsFinal = true;
            nodes[curr].Freq = (byte)p;
        }

        var offsets = new uint[nodes.Count];
        uint ptr = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            offsets[i] = ptr;
            ptr += 2;
            if (nodes[i].IsFinal)
                ptr += 2;
            ptr += (uint)nodes[i].Children.Count * FstFormatConstants.LemmaArcStrideBytes;
        }

        byte[] bytes = new byte[ptr];
        int w = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            TinyNode n = nodes[i];
            bytes[w++] = (byte)(n.IsFinal ? FstNodeFlags.IsFinal | FstNodeFlags.HasPayload : FstNodeFlags.None);
            bytes[w++] = (byte)n.Children.Count;

            if (n.IsFinal)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(w, 2), n.Freq);
                w += 2;
            }

            foreach ((char ch, int childIdx) in n.Children)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(w, 2), ch);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(w + 2, 4), offsets[childIdx]);
                w += FstFormatConstants.LemmaArcStrideBytes;
            }
        }

        return bytes;
    }

    private sealed class TinyNode
    {
        public bool IsFinal { get; set; }
        public byte Freq { get; set; }
        public SortedDictionary<char, int> Children { get; } = [];
    }
}
