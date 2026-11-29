using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Lexicon;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Binary tagset codec matching <see cref="SyntheticFstStreamBuilder"/> serialization framing.
/// Validates framing strictly to verify decoder error propagation in engine tests.
/// </summary>
public sealed class SyntheticMorphologyDecoder : IMorphologyDecoder<SyntheticMorphologyTag>
{
    public static byte[] Encode(IReadOnlyList<SyntheticMorphologyTag> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        if (tags.Count == 0)
            return [];

        using var ms = new MemoryStream();
        foreach (SyntheticMorphologyTag tag in tags)
        {
            byte[] posBytes = Encoding.UTF8.GetBytes(tag.PartOfSpeech);
            byte[] featBytes = Encoding.UTF8.GetBytes(tag.Features);

            if (posBytes.Length > byte.MaxValue || featBytes.Length > byte.MaxValue)
                throw new ArgumentException("Synthetic tag fields exceed 255 UTF-8 bytes.");

            ms.WriteByte((byte)posBytes.Length);
            ms.Write(posBytes);
            ms.WriteByte((byte)featBytes.Length);
            ms.Write(featBytes);
        }

        return ms.ToArray();
    }

    public Result<SyntheticMorphologyTag[]> Decode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            return Result<SyntheticMorphologyTag[]>.Ok([]);

        var list = new List<SyntheticMorphologyTag>();
        var pool = new Dictionary<SyntheticMorphologyTag, SyntheticMorphologyTag>();
        int offset = 0;

        while (offset < data.Length)
        {
            byte posLen = data[offset++];
            if (posLen == 0 || offset + posLen >= data.Length)
                return EngineErrors.CorruptedBinary("synthetic.tagsBlob", $"Invalid POS length at offset {offset - 1}.");

            string pos = Encoding.UTF8.GetString(data.Slice(offset, posLen));
            offset += posLen;

            byte featLen = data[offset++];
            if (offset + featLen > data.Length)
                return EngineErrors.CorruptedBinary("synthetic.tagsBlob", $"Truncated features payload at offset {offset - 1}.");

            string features = featLen > 0 ? Encoding.UTF8.GetString(data.Slice(offset, featLen)) : string.Empty;
            offset += featLen;

            var candidate = new SyntheticMorphologyTag(pos, features);
            if (pool.TryGetValue(candidate, out SyntheticMorphologyTag? interned))
            {
                list.Add(interned);
            }
            else
            {
                pool[candidate] = candidate;
                list.Add(candidate);
            }
        }

        return Result<SyntheticMorphologyTag[]>.Ok([.. list]);
    }
}
