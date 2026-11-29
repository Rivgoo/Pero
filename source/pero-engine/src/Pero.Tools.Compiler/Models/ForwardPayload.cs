using Pero.Core.Common.Guards;

namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Build-time forward DAWG terminal payload storing quantized frequency and morphology rule identifiers.
/// </summary>
public sealed class ForwardPayload : IEquatable<ForwardPayload>
{
    public ForwardPayload(byte frequency, ushort[] ruleIds)
    {
        Guard.NotNull(ruleIds);

        Frequency = frequency;
        RuleIds = ruleIds;
    }

    public byte Frequency { get; }
    public ushort[] RuleIds { get; }

    public bool Equals(ForwardPayload? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return Frequency == other.Frequency && RuleIds.AsSpan().SequenceEqual(other.RuleIds);
    }

    public override bool Equals(object? obj) => Equals(obj as ForwardPayload);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Frequency);

        foreach (ushort id in RuleIds)
            hash.Add(id);

        return hash.ToHashCode();
    }
}
