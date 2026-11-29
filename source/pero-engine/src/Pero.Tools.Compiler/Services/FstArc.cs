namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Compact value-type transition arc stored inside minimized or active DAWG nodes.
/// </summary>
public readonly record struct FstArc<TPayload>(char Key, FstNode<TPayload> Target)
    where TPayload : IEquatable<TPayload>;
