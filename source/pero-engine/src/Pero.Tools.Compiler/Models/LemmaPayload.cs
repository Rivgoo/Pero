namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Build-time lemma DAWG terminal payload pointing into the deduplicated paradigm table.
/// </summary>
public sealed class LemmaPayload(ushort paradigmId) : IEquatable<LemmaPayload>
{
    public ushort ParadigmId { get; } = paradigmId;

    public bool Equals(LemmaPayload? other)
    {
        if (other is null)
            return false;

        return ReferenceEquals(this, other) || ParadigmId == other.ParadigmId;
    }

    public override bool Equals(object? obj) => Equals(obj as LemmaPayload);

    public override int GetHashCode() => ParadigmId.GetHashCode();
}
