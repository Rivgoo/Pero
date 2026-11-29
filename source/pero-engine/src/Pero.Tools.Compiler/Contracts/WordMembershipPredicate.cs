namespace Pero.Tools.Compiler.Contracts;

/// <summary>
/// Allocation-free vocabulary filter invoked during corpus N-gram harvesting.
/// </summary>
public delegate bool WordMembershipPredicate(ReadOnlySpan<char> word);
