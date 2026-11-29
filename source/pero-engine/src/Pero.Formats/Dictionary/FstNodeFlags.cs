namespace Pero.Formats.Dictionary;

[Flags]
public enum FstNodeFlags : byte
{
    None = 0,
    IsFinal = 1 << 0,
    HasPayload = 1 << 1
}
