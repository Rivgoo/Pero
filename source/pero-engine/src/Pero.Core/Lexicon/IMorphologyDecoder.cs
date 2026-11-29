using Pero.Core.Common.Results;
using Pero.Core.Morphology;

namespace Pero.Core.Lexicon;

/// <summary>
/// Decodes serialized binary tagset blobs into language-specific flyweight <typeparamref name="TTag"/> arrays.
/// </summary>
public interface IMorphologyDecoder<TTag> where TTag : MorphologicalTag
{
    Result<TTag[]> Decode(ReadOnlySpan<byte> data);
}
