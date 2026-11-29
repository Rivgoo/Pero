using System.Text;

namespace Pero.Formats.Encoding;

/// <summary>
/// Serializes and deserializes fixed-width null-padded UTF-8/ASCII language codes inside binary headers.
/// </summary>
public static class FixedAsciiTagCodec
{
    public static void Write(Span<byte> destination, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        int byteCount = System.Text.Encoding.UTF8.GetByteCount(value);
        if (byteCount > destination.Length)
            throw new ArgumentException($"Language tag '{value}' exceeds fixed {destination.Length}-byte header limit.", nameof(value));

        destination.Clear();
        System.Text.Encoding.UTF8.GetBytes(value, destination);
    }

    public static bool TryRead(ReadOnlySpan<byte> source, out string value)
    {
        int terminatorIndex = source.IndexOf((byte)0);
        ReadOnlySpan<byte> slice = terminatorIndex >= 0 ? source[..terminatorIndex] : source;

        if (slice.IsEmpty)
        {
            value = string.Empty;
            return false;
        }

        foreach (byte b in slice)
        {
            if (b is < 0x20 or > 0x7E)
            {
                value = string.Empty;
                return false;
            }
        }

        string candidate = System.Text.Encoding.ASCII.GetString(slice);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            value = string.Empty;
            return false;
        }

        value = candidate;
        return true;
    }
}
