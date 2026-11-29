namespace Pero.Formats.Headers;

public readonly record struct HeaderParseOutcome<THeader>(
    HeaderParseStatus Status,
    THeader Header,
    uint FoundMagic = 0,
    ushort FoundVersion = 0,
    string? DiagnosticMessage = null)
    where THeader : struct
{
    public bool IsSuccess => Status == HeaderParseStatus.Success;
}
