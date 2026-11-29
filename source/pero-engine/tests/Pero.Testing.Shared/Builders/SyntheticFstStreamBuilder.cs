using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pero.Core.Identity;
using Pero.Formats.Checksums;
using Pero.Formats.Dictionary;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Compiles tiny, deterministic Format v2 <c>.perodic</c> binary lexicons in memory using only <c>Pero.Formats</c>,
/// enabling <c>Pero.Tests.Engine</c> to test FST/Fuzzy/SymSpell subsystems without coupling to <c>Pero.Tools.Compiler</c>.
/// </summary>
public sealed class SyntheticFstStreamBuilder
{
    private readonly LanguageCode _language;
    private readonly List<(string Form, string Lemma, SyntheticMorphologyTag Tag, byte Frequency)> _entries = [];

    public SyntheticFstStreamBuilder(LanguageCode? language = null) =>
        _language = language ?? LanguageCode.UkUa;

    public SyntheticFstStreamBuilder AddEntry(
        string form,
        string lemma,
        SyntheticMorphologyTag tag,
        byte frequency = 15)
    {
        ArgumentException.ThrowIfNullOrEmpty(form);
        ArgumentException.ThrowIfNullOrEmpty(lemma);
        ArgumentNullException.ThrowIfNull(tag);

        _entries.Add((form, lemma, tag, frequency));
        return this;
    }

    public SyntheticFstStreamBuilder AddEntry(string word, string pos = "noun", string features = "", byte frequency = 15) =>
        AddEntry(word, word, new SyntheticMorphologyTag(pos, features), frequency);

    public MemoryStream BuildCompressedStream() => new(BuildCompressedBytes());

    public byte[] BuildCompressedBytes()
    {
        var tagRegistry = new Dictionary<SyntheticMorphologyTag, ushort>();
        var tags = new List<SyntheticMorphologyTag>();

        var suffixPool = new StringBuilder();
        var suffixRegistry = new Dictionary<string, (uint Offset, byte Length)>(StringComparer.Ordinal);

        var forwardRuleRegistry = new Dictionary<FlatMorphologyRule, ushort>();
        var forwardRules = new List<FlatMorphologyRule>();
        var reverseRuleRegistry = new Dictionary<FlatMorphologyRule, ushort>();
        var reverseRules = new List<FlatMorphologyRule>();

        var formEntries = new SortedDictionary<string, (byte Freq, HashSet<ushort> RuleIds)>(StringComparer.Ordinal);
        var lemmaRules = new SortedDictionary<string, HashSet<ushort>>(StringComparer.Ordinal);

        foreach ((string form, string lemma, SyntheticMorphologyTag tag, byte frequency) in _entries)
        {
            if (!tagRegistry.TryGetValue(tag, out ushort tagId))
            {
                tagId = checked((ushort)tags.Count);
                tagRegistry[tag] = tagId;
                tags.Add(tag);
            }

            ushort forwardRuleId = RegisterFlatRule(form, lemma, tagId, suffixPool, suffixRegistry, forwardRuleRegistry, forwardRules);
            if (!formEntries.TryGetValue(form, out var formRecord))
            {
                formRecord = (frequency, []);
                formEntries[form] = formRecord;
            }
            else if (frequency > formRecord.Freq)
            {
                formRecord = (frequency, formRecord.RuleIds);
                formEntries[form] = formRecord;
            }
            formRecord.RuleIds.Add(forwardRuleId);

            ushort reverseRuleId = RegisterFlatRule(lemma, form, tagId, suffixPool, suffixRegistry, reverseRuleRegistry, reverseRules);
            if (!lemmaRules.TryGetValue(lemma, out HashSet<ushort>? lemmaRuleSet))
            {
                lemmaRuleSet = [];
                lemmaRules[lemma] = lemmaRuleSet;
            }
            lemmaRuleSet.Add(reverseRuleId);
        }

        var paradigms = new List<ushort[]>();
        var lemmaPayloads = new SortedDictionary<string, ushort>(StringComparer.Ordinal);
        foreach ((string lemma, HashSet<ushort> ruleSet) in lemmaRules)
        {
            ushort[] sortedRules = ruleSet.Order().ToArray();
            ushort paradigmId = checked((ushort)paradigms.Count);
            paradigms.Add(sortedRules);
            lemmaPayloads[lemma] = paradigmId;
        }

        byte[] forwardFst = BuildForwardFst(formEntries);
        byte[] lemmaFst = BuildLemmaFst(lemmaPayloads);
        byte[] tagsBlob = SyntheticMorphologyDecoder.Encode(tags);
        byte[] suffixBytes = Encoding.UTF8.GetBytes(suffixPool.ToString());

        using var payloadStream = new MemoryStream();
        WritePayload(payloadStream, tagsBlob, suffixBytes, forwardRules, reverseRules, paradigms, forwardFst, lemmaFst);

        byte[] payload = payloadStream.ToArray();
        uint crc32 = Crc32.Compute(payload);

        var header = new FstBinaryHeaderV2(
            _language.Value,
            checked((uint)formEntries.Count),
            checked((uint)lemmaPayloads.Count),
            checked((uint)tagsBlob.Length),
            checked((uint)forwardRules.Count),
            checked((uint)reverseRules.Count),
            checked((uint)paradigms.Count),
            checked((uint)forwardFst.Length),
            checked((uint)lemmaFst.Length),
            crc32);

        using var compressedOutput = new MemoryStream();
        using (var deflate = new DeflateStream(compressedOutput, CompressionLevel.Fastest, leaveOpen: true))
        {
            header.WriteTo(deflate);
            deflate.Write(payload);
        }

        return compressedOutput.ToArray();
    }

    private static ushort RegisterFlatRule(
        string source,
        string target,
        ushort tagId,
        StringBuilder suffixPool,
        Dictionary<string, (uint Offset, byte Length)> suffixRegistry,
        Dictionary<FlatMorphologyRule, ushort> registry,
        List<FlatMorphologyRule> rules)
    {
        int commonPrefix = 0;
        int minLen = Math.Min(source.Length, target.Length);
        while (commonPrefix < minLen && source[commonPrefix] == target[commonPrefix])
            commonPrefix++;

        byte cutLen = checked((byte)(source.Length - commonPrefix));
        string addSuffix = target[commonPrefix..];

        if (!suffixRegistry.TryGetValue(addSuffix, out (uint Offset, byte Length) suffixInfo))
        {
            suffixInfo = (checked((uint)suffixPool.Length), checked((byte)addSuffix.Length));
            suffixPool.Append(addSuffix);
            suffixRegistry[addSuffix] = suffixInfo;
        }

        var flat = new FlatMorphologyRule(cutLen, suffixInfo.Offset, suffixInfo.Length, tagId);
        if (!registry.TryGetValue(flat, out ushort ruleId))
        {
            ruleId = checked((ushort)rules.Count);
            registry[flat] = ruleId;
            rules.Add(flat);
        }

        return ruleId;
    }

    private static byte[] BuildForwardFst(SortedDictionary<string, (byte Freq, HashSet<ushort> RuleIds)> entries)
    {
        if (entries.Count == 0)
            return [];

        var root = new TrieNode<(byte Freq, ushort[] RuleIds)>();
        foreach ((string form, (byte freq, HashSet<ushort> ruleIds)) in entries)
            InsertTrie(root, form, (freq, ruleIds.Order().ToArray()));

        List<TrieNode<(byte Freq, ushort[] RuleIds)>> nodes = CollectPreorder(root);
        var offsets = new Dictionary<TrieNode<(byte Freq, ushort[] RuleIds)>, uint>(nodes.Count);

        uint cursor = 0;
        foreach (var node in nodes)
        {
            offsets[node] = cursor;
            cursor += 2;
            if (node.HasPayload)
                cursor += 3u + ((uint)node.Payload.RuleIds.Length * 2u);

            cursor += (uint)node.Children.Count * FstFormatConstants.ForwardArcStrideBytes;
        }

        byte[] bytes = new byte[cursor];
        int ptr = 0;

        foreach (var node in nodes)
        {
            var flags = node.HasPayload ? FstNodeFlags.IsFinal | FstNodeFlags.HasPayload : FstNodeFlags.None;
            bytes[ptr++] = (byte)flags;
            bytes[ptr++] = checked((byte)node.Children.Count);

            if (node.HasPayload)
            {
                bytes[ptr++] = node.Payload.Freq;
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), checked((ushort)node.Payload.RuleIds.Length));
                ptr += 2;

                foreach (ushort ruleId in node.Payload.RuleIds)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), ruleId);
                    ptr += 2;
                }
            }

            foreach ((char key, var child) in node.Children)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), key);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(ptr + 2, 4), offsets[child]);
                ptr += FstFormatConstants.ForwardArcStrideBytes;
            }
        }

        return bytes;
    }

    private static byte[] BuildLemmaFst(SortedDictionary<string, ushort> lemmas)
    {
        if (lemmas.Count == 0)
            return [];

        var root = new TrieNode<ushort>();
        foreach ((string lemma, ushort paradigmId) in lemmas)
            InsertTrie(root, lemma, paradigmId);

        List<TrieNode<ushort>> nodes = CollectPreorder(root);
        var offsets = new Dictionary<TrieNode<ushort>, uint>(nodes.Count);

        uint cursor = 0;
        foreach (var node in nodes)
        {
            offsets[node] = cursor;
            cursor += 2;
            if (node.HasPayload)
                cursor += 2;

            cursor += (uint)node.Children.Count * FstFormatConstants.LemmaArcStrideBytes;
        }

        byte[] bytes = new byte[cursor];
        int ptr = 0;

        foreach (var node in nodes)
        {
            var flags = node.HasPayload ? FstNodeFlags.IsFinal | FstNodeFlags.HasPayload : FstNodeFlags.None;
            bytes[ptr++] = (byte)flags;
            bytes[ptr++] = checked((byte)node.Children.Count);

            if (node.HasPayload)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), node.Payload);
                ptr += 2;
            }

            foreach ((char key, var child) in node.Children)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ptr, 2), key);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(ptr + 2, 4), offsets[child]);
                ptr += FstFormatConstants.LemmaArcStrideBytes;
            }
        }

        return bytes;
    }

    private static void WritePayload(
        MemoryStream stream,
        byte[] tagsBlob,
        byte[] suffixBytes,
        List<FlatMorphologyRule> forwardRules,
        List<FlatMorphologyRule> reverseRules,
        List<ushort[]> paradigms,
        byte[] forwardFst,
        byte[] lemmaFst)
    {
        Span<byte> uintBuf = stackalloc byte[4];
        Span<byte> ushortBuf = stackalloc byte[2];
        Span<byte> ruleBuf = stackalloc byte[FlatMorphologyRule.SerializedSizeBytes];

        stream.Write(tagsBlob);

        BinaryPrimitives.WriteUInt32LittleEndian(uintBuf, checked((uint)suffixBytes.Length));
        stream.Write(uintBuf);
        stream.Write(suffixBytes);

        foreach (FlatMorphologyRule rule in forwardRules)
        {
            rule.WriteTo(ruleBuf);
            stream.Write(ruleBuf);
        }

        foreach (FlatMorphologyRule rule in reverseRules)
        {
            rule.WriteTo(ruleBuf);
            stream.Write(ruleBuf);
        }

        foreach (ushort[] paradigm in paradigms)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(ushortBuf, checked((ushort)paradigm.Length));
            stream.Write(ushortBuf);
            foreach (ushort ruleId in paradigm)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(ushortBuf, ruleId);
                stream.Write(ushortBuf);
            }
        }

        stream.Write(forwardFst);
        stream.Write(lemmaFst);
    }

    private static void InsertTrie<TPayload>(TrieNode<TPayload> root, string word, TPayload payload)
    {
        var current = root;
        foreach (char c in word)
        {
            if (!current.Children.TryGetValue(c, out TrieNode<TPayload>? next))
            {
                next = new TrieNode<TPayload>();
                current.Children[c] = next;
            }

            current = next;
        }

        current.HasPayload = true;
        current.Payload = payload;
    }

    private static List<TrieNode<TPayload>> CollectPreorder<TPayload>(TrieNode<TPayload> root)
    {
        var list = new List<TrieNode<TPayload>>();
        var stack = new Stack<TrieNode<TPayload>>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            list.Add(node);

            TrieNode<TPayload>[] children = [.. node.Children.Values];
            for (int i = children.Length - 1; i >= 0; i--)
                stack.Push(children[i]);
        }

        return list;
    }

    private sealed class TrieNode<TPayload>
    {
        public bool HasPayload { get; set; }
        public TPayload Payload { get; set; } = default!;
        public SortedDictionary<char, TrieNode<TPayload>> Children { get; } = [];
    }
}
