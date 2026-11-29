namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public sealed class FrequencyCachePayload
{
    public string CorpusDirectory { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public long TotalBytes { get; set; }
    public DateTime LatestWriteUtc { get; set; }
    public string SourceDictionaryFile { get; set; } = string.Empty;
    public bool FilteredByDictionary { get; set; }
    public bool LowercaseEntries { get; set; }
    public bool NormalizeApostrophes { get; set; }
    public DateTime CreatedUtc { get; set; }
    public Dictionary<string, byte> Frequencies { get; set; } = [];
}
