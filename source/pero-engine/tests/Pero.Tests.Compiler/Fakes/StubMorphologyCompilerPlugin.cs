using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Formats.Dictionary;
using Pero.Testing.Shared.Builders;
using Pero.Tools.Compiler.Contracts;
using Pero.Tools.Compiler.Errors;

namespace Pero.Tests.Compiler.Fakes;

internal sealed class StubMorphologyCompilerPlugin : IMorphologyCompilerPlugin
{
    private readonly Dictionary<SyntheticMorphologyTag, ushort> _registry = [];
    private readonly List<SyntheticMorphologyTag> _tags = [];

    public int TagCount => _tags.Count;
    public Error? InjectedAddError { get; set; }
    public Error? InjectedSerializeError { get; set; }
    public string? FailOnTagString { get; set; }

    public Result<ushort> GetOrAddTagId(string tagString)
    {
        if (InjectedAddError is not null)
            return InjectedAddError;

        if (FailOnTagString is not null && string.Equals(tagString, FailOnTagString, StringComparison.Ordinal))
            return Error.Format("Compiler.InvalidStubTag", "Rejected stub tag '{0}'.", tagString);

        if (string.IsNullOrWhiteSpace(tagString))
            return Error.Validation("Compiler.EmptyStubTag", "Tag string cannot be blank.");

        int colonIndex = tagString.IndexOf(':');
        string pos = colonIndex >= 0 ? tagString[..colonIndex] : tagString;
        string features = colonIndex >= 0 ? tagString[(colonIndex + 1)..] : string.Empty;

        if (string.IsNullOrWhiteSpace(pos))
            return Error.Validation("Compiler.EmptyStubPos", "POS part cannot be empty.");

        var tag = new SyntheticMorphologyTag(pos, features);
        if (_registry.TryGetValue(tag, out ushort existingId))
            return Result<ushort>.Ok(existingId);

        if (_tags.Count >= FstFormatConstants.MaxRulesCount)
            return CompilerErrors.TagLimitExceeded(FstFormatConstants.MaxRulesCount);

        ushort newId = checked((ushort)_tags.Count);
        _registry[tag] = newId;
        _tags.Add(tag);
        return Result<ushort>.Ok(newId);
    }

    public Result<byte[]> SerializeTags()
    {
        if (InjectedSerializeError is not null)
            return InjectedSerializeError;

        return Result<byte[]>.Ok(SyntheticMorphologyDecoder.Encode(_tags));
    }
}
