namespace Pero.Formats.Headers;

public enum HeaderParseStatus
{
    Success = 0,
    Truncated = 1,
    InvalidMagic = 2,
    UnsupportedVersion = 3,
    InvalidMetadata = 4
}
