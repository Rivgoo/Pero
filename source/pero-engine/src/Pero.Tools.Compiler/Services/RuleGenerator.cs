using Pero.Core.Common.Guards;
using Pero.Core.Common.Results;
using Pero.Formats.Dictionary;
using Pero.Tools.Compiler.Errors;
using Pero.Tools.Compiler.Models;

namespace Pero.Tools.Compiler.Services;

/// <summary>
/// Derives compact suffix cut/append rules between inflected forms and lemmas with strict overflow guards.
/// </summary>
public static class RuleGenerator
{
    public static Result<MorphologyRule> Generate(string form, string lemma, ushort tagId)
    {
        Guard.NotNullOrEmpty(form);
        Guard.NotNullOrEmpty(lemma);

        return Generate(form.AsSpan(), lemma.AsSpan(), tagId);
    }

    public static Result<MorphologyRule> Generate(ReadOnlySpan<char> form, ReadOnlySpan<char> lemma, ushort tagId)
    {
        if (form.IsEmpty)
            throw new ArgumentException("Form cannot be empty.", nameof(form));

        if (lemma.IsEmpty)
            throw new ArgumentException("Lemma cannot be empty.", nameof(lemma));

        int commonPrefixLength = 0;
        int minLength = Math.Min(form.Length, lemma.Length);
        while (commonPrefixLength < minLength && form[commonPrefixLength] == lemma[commonPrefixLength])
            commonPrefixLength++;

        int rawCutLength = form.Length - commonPrefixLength;
        if (rawCutLength > FstFormatConstants.MaxCutLength)
            return CompilerErrors.CutLengthExceeded(form.ToString(), rawCutLength, FstFormatConstants.MaxCutLength);

        ReadOnlySpan<char> addSuffixSpan = lemma[commonPrefixLength..];
        if (addSuffixSpan.Length > FstFormatConstants.MaxSuffixLength)
        {
            return CompilerErrors.SuffixLengthExceeded(
                addSuffixSpan.ToString(),
                addSuffixSpan.Length,
                FstFormatConstants.MaxSuffixLength);
        }

        if (HasUnpairedSurrogates(addSuffixSpan))
            return CompilerErrors.UnpairedSurrogateInSuffix(addSuffixSpan.ToString());

        string addSuffix = addSuffixSpan.IsEmpty ? string.Empty : addSuffixSpan.ToString();
        return Result<MorphologyRule>.Ok(
            new MorphologyRule((byte)rawCutLength, addSuffix, tagId));
    }

    public static string Apply(string form, MorphologyRule rule)
    {
        Guard.NotNull(form);

        if (rule.CutLength > form.Length)
            return form;

        int prefixLength = form.Length - rule.CutLength;
        return string.Concat(form.AsSpan(0, prefixLength), rule.AddSuffix.AsSpan());
    }

    private static bool HasUnpairedSurrogates(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                    return true;

                i++;
                continue;
            }

            if (char.IsLowSurrogate(c))
                return true;
        }

        return false;
    }
}
