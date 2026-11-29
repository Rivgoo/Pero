using Pero.Core.Common.Results;

namespace Pero.Tools.Compiler.Contracts;

/// <summary>
/// Defines how language-specific textual morphology tags are parsed, deduplicated, and serialized
/// into a compact binary blob embedded inside compiled <c>.perodic</c> dictionaries.
/// </summary>
public interface IMorphologyCompilerPlugin
{
    int TagCount { get; }

    Result<ushort> GetOrAddTagId(string tagString);

    Result<byte[]> SerializeTags();
}
