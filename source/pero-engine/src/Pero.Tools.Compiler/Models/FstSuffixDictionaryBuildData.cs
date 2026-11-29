using System.Text;
using Pero.Formats.Dictionary;
using Pero.Tools.Compiler.Services;

namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Intermediate compilation store supporting staged memory reclamation as each FST graph is materialized.
/// </summary>
public sealed class FstSuffixDictionaryBuildData
{
    public byte[] TagsBlob { get; set; } = [];
    public int TagsetsCount { get; set; }
    public uint EntryCount { get; set; }
    public uint LemmaCount { get; set; }
    public int SkippedLinesCount { get; set; }
    public StringBuilder SuffixPool { get; } = new();
    public Dictionary<string, (uint Offset, byte Length)> SuffixRegistry { get; } = new(StringComparer.Ordinal);
    public List<FlatMorphologyRule> Rules { get; } = [];
    public List<FlatMorphologyRule> ReverseRules { get; } = [];
    public Dictionary<string, int> FormMap { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> LemmaMap { get; } = new(StringComparer.Ordinal);
    public CompactRuleStore ForwardRuleStore { get; } = new();
    public CompactRuleStore ReverseRuleStore { get; } = new();
    public List<ushort[]> Paradigms { get; } = [];
    public List<(string Lemma, LemmaPayload Payload)> LemmaEntries { get; set; } = [];
    public FstNode<ForwardPayload>? ForwardRoot { get; set; }
    public FstNode<LemmaPayload>? LemmaRoot { get; set; }

    public void ReleaseLemmaParsingState()
    {
        LemmaMap.Clear();
        LemmaMap.TrimExcess();
        ReverseRuleStore.Clear();
    }

    public void ReleaseForwardParsingState()
    {
        FormMap.Clear();
        FormMap.TrimExcess();
        ForwardRuleStore.Clear();
    }

    public void ReleaseForwardTree() =>
        ForwardRoot = null;

    public void ReleaseLemmaTree()
    {
        LemmaEntries.Clear();
        LemmaEntries.TrimExcess();
        LemmaRoot = null;
    }
}
