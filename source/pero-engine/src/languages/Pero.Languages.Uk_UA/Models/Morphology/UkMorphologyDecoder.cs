using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Lexicon;

namespace Pero.Languages.Uk_UA.Models.Morphology;

public sealed class UkMorphologyDecoder : IMorphologyDecoder<UkMorphologyTag>
{
    private const int SerializedTagSize = 10;

    public Result<UkMorphologyTag[]> Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length % SerializedTagSize != 0)
        {
            return EngineErrors.CorruptedBinary(
                "uk_UA.perodic:tagsBlob",
                $"Tag blob length ({data.Length} bytes) is not a multiple of {SerializedTagSize}.");
        }

        int count = data.Length / SerializedTagSize;
        if (count == 0)
            return Result<UkMorphologyTag[]>.Ok([]);

        var tags = new UkMorphologyTag[count];
        var internPool = new Dictionary<UkMorphologyTag, UkMorphologyTag>(count);

        for (int i = 0; i < count; i++)
        {
            int offset = i * SerializedTagSize;
            ReadOnlySpan<byte> slice = data.Slice(offset, SerializedTagSize);

            var candidate = new UkMorphologyTag(
                (PartOfSpeech)slice[0],
                (GrammarCase)slice[1],
                (GrammarGender)slice[2],
                (GrammarNumber)slice[3],
                (GrammarAnimacy)slice[4],
                (GrammarAspect)slice[5],
                (GrammarTense)slice[6],
                (GrammarPerson)slice[7],
                (GrammarFeatures)BinaryPrimitives.ReadUInt16LittleEndian(slice.Slice(8, 2)));

            if (internPool.TryGetValue(candidate, out UkMorphologyTag? existing))
            {
                tags[i] = existing;
            }
            else
            {
                internPool[candidate] = candidate;
                tags[i] = candidate;
            }
        }

        return Result<UkMorphologyTag[]>.Ok(tags);
    }
}
