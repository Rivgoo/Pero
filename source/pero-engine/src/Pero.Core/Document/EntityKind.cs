namespace Pero.Core.Document;

public enum EntityKind
{
    None = 0,
    Url = 1,
    Email = 2,
    CodeSnippet = 3,
    FilePath = 4,
    FileName = 5,
    Mention = 6,
    Date = 7,
    Time = 8,
    Currency = 9,
    IpAddress = 10,
    MacAddress = 11,
    PhoneNumber = 12,
    VersionNumber = 13,
    Guid = 14,
    HexColor = 15,
    MarkdownFormat = 16,
    Coordinates = 17,
    CryptoWallet = 18,
    Dimensions = 19
}
