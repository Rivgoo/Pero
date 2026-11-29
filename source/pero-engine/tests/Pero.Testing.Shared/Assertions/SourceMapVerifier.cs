using FluentAssertions.Execution;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Testing.Shared.Assertions;

/// <summary>
/// Verifies mathematical monotonicity, bounds containment, and re-normalization invariance
/// on <see cref="SourceMap"/> projections across both contraction and expansion anchors.
/// </summary>
public static class SourceMapVerifier
{
    public static void VerifyInvariants(SourceText rawText, string normalizedText, SourceMap map)
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(normalizedText);
        ArgumentNullException.ThrowIfNull(map);

        using var scope = new AssertionScope();

        map.RawLength.Should().Be(rawText.Length);
        map.NormalizedLength.Should().Be(normalizedText.Length);

        bool stringsEqual = string.Equals(rawText.Value, normalizedText, StringComparison.Ordinal);
        if (stringsEqual && map.Anchors.Count == 0)
            map.IsIdentity.Should().BeTrue();
        else if (rawText.Length != normalizedText.Length)
            map.IsIdentity.Should().BeFalse();

        if (normalizedText.Length == 0)
        {
            TextSpan emptyMapped = map.MapToRaw(TextSpan.Empty);
            emptyMapped.Length.Should().Be(0);
            emptyMapped.Start.Should().BeInRange(0, rawText.Length);
            return;
        }

        TextSpan fullMapped = map.MapToRaw(new TextSpan(0, normalizedText.Length));
        fullMapped.Start.Should().BeInRange(0, rawText.Length);
        fullMapped.End.Should().BeInRange(fullMapped.Start, rawText.Length);

        int previousRawStart = 0;
        int previousRawEnd = 0;

        for (int i = 0; i < normalizedText.Length; i++)
        {
            var singleCharSpan = new TextSpan(i, 1);
            TextSpan mappedChar = map.MapToRaw(singleCharSpan);

            mappedChar.Start.Should().BeInRange(0, rawText.Length, $"char span [{i}..{i + 1}) start out of bounds");
            mappedChar.End.Should().BeInRange(mappedChar.Start, rawText.Length, $"char span [{i}..{i + 1}) end out of bounds");

            mappedChar.Start.Should().BeGreaterThanOrEqualTo(
                previousRawStart,
                $"start monotonicity violated between normalized positions {i - 1} and {i}");

            mappedChar.End.Should().BeGreaterThanOrEqualTo(
                previousRawEnd,
                $"end monotonicity violated between normalized positions {i - 1} and {i}");

            if (!IsStrictlyInsideNormalizedAnchor(map, i))
            {
                mappedChar.Start.Should().BeGreaterThanOrEqualTo(
                    previousRawEnd,
                    $"cluster-boundary separation violated between normalized positions {i - 1} and {i}");
            }

            previousRawStart = mappedChar.Start;
            previousRawEnd = mappedChar.End;
        }
    }

    public static void VerifyTokenRoundTrip(
        SourceText rawText,
        string normalizedText,
        SourceMap map,
        IReadOnlyList<Token> tokens,
        ITextNormalizer normalizer)
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(normalizedText);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(normalizer);

        VerifyInvariants(rawText, normalizedText, map);

        using var scope = new AssertionScope();
        int prevRawEnd = 0;

        foreach (Token token in tokens)
        {
            TextSpan projected = map.MapToRaw(token.Span);
            projected.Start.Should().BeGreaterThanOrEqualTo(prevRawEnd, $"token '{token.Text}' overlaps prior projected span");
            projected.End.Should().BeLessThanOrEqualTo(rawText.Length);

            string rawSlice = rawText.Slice(projected);
            NormalizedTextResult renormalized = normalizer.Normalize(new SourceText(rawSlice));
            renormalized.NormalizedText.Should().Be(
                token.Text,
                $"token '{token.Text}' at norm {token.Span} mapped to raw {projected} ('{rawSlice}')");

            prevRawEnd = projected.End;
        }
    }

    private static bool IsStrictlyInsideNormalizedAnchor(SourceMap map, int normalizedPosition)
    {
        for (int a = 0; a < map.Anchors.Count; a++)
        {
            OffsetAnchor anchor = map.Anchors[a];
            if (anchor.NormalizedStart < normalizedPosition && normalizedPosition < anchor.NormalizedEnd)
                return true;
        }

        return false;
    }
}
