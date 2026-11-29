using FluentAssertions.Execution;
using Pero.Core.Document;
using Pero.Testing.Shared.Data.Tokenization;

namespace Pero.Testing.Shared.Assertions;

/// <summary>
/// Asserts exact <see cref="Token"/> sequence alignment including <see cref="TokenKind"/>,
/// <see cref="EntityKind"/>, <see cref="TokenTraits"/>, and UTF-16 span geometry.
/// </summary>
public static class TokenVerifier
{
    public static void Verify(
        string input,
        IReadOnlyList<Token> actualTokens,
        IReadOnlyList<ExpectedToken> expectedTokens,
        string? contextLabel = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(actualTokens);
        ArgumentNullException.ThrowIfNull(expectedTokens);

        string header = string.IsNullOrWhiteSpace(contextLabel) ? string.Empty : $"{contextLabel}: ";
        string actualSummary = string.Join(", ", actualTokens.Select(static t => $"[{t.Kind}] '{t.Text}' {t.Span}"));

        using var scope = new AssertionScope();

        actualTokens.Should().HaveSameCount(
            expectedTokens,
            $"{header}Input '{input}' expected {expectedTokens.Count} tokens but got {actualTokens.Count}.\nActual: {actualSummary}");

        int pairCount = Math.Min(actualTokens.Count, expectedTokens.Count);
        for (int i = 0; i < pairCount; i++)
        {
            Token actual = actualTokens[i];
            ExpectedToken expected = expectedTokens[i];

            Enum.TryParse(expected.Kind, ignoreCase: true, out TokenKind expectedKind)
                .Should().BeTrue($"{header}'{expected.Kind}' must be a valid TokenKind at index {i}.");

            actual.Kind.Should().Be(expectedKind, $"{header}Token[{i}] Kind mismatch.");
            actual.Text.Should().Be(expected.Text, $"{header}Token[{i}] Text mismatch.");
            actual.NormalizedText.Should().Be(expected.NormalizedText, $"{header}Token[{i}] NormalizedText mismatch.");
            actual.Span.Start.Should().Be(expected.Start, $"{header}Token[{i}] Span.Start mismatch.");
            actual.Span.Length.Should().Be(expected.Length, $"{header}Token[{i}] Span.Length mismatch.");

            if (!string.IsNullOrWhiteSpace(expected.EntityKind))
            {
                Enum.TryParse(expected.EntityKind, ignoreCase: true, out EntityKind expectedEntity)
                    .Should().BeTrue($"{header}'{expected.EntityKind}' must be a valid EntityKind at index {i}.");
                actual.EntityKind.Should().Be(expectedEntity, $"{header}Token[{i}] EntityKind mismatch.");
            }

            VerifyTraits(actual, expected, i, header);
        }
    }

    private static void VerifyTraits(Token actual, ExpectedToken expected, int index, string header)
    {
        if (expected.RequiredTraits is not null)
        {
            foreach (string rawTrait in expected.RequiredTraits)
            {
                Enum.TryParse(rawTrait, ignoreCase: true, out TokenTraits requiredTrait)
                    .Should().BeTrue($"{header}'{rawTrait}' must be a valid TokenTraits value.");

                actual.HasTrait(requiredTrait)
                    .Should().BeTrue($"{header}Token[{index}] ('{actual.Text}') missing required trait {requiredTrait}. Actual: {actual.Traits}");
            }
        }

        if (expected.ForbiddenTraits is null)
            return;

        foreach (string rawTrait in expected.ForbiddenTraits)
        {
            Enum.TryParse(rawTrait, ignoreCase: true, out TokenTraits forbiddenTrait)
                .Should().BeTrue($"{header}'{rawTrait}' must be a valid TokenTraits value.");

            actual.HasTrait(forbiddenTrait)
                .Should().BeFalse($"{header}Token[{index}] ('{actual.Text}') should not have trait {forbiddenTrait}. Actual: {actual.Traits}");
        }
    }
}
