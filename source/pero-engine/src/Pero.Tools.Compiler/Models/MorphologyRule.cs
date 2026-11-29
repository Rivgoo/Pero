namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Build-time suffix transformation rule converting between surface forms and lemmas.
/// </summary>
public readonly record struct MorphologyRule(
    byte CutLength,
    string AddSuffix,
    ushort TagId);
