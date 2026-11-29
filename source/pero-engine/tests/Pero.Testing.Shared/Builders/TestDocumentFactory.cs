using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Testing.Shared.Builders;

/// <summary>
/// Constructs indexed <see cref="AnalyzedDocument"/>, <see cref="Paragraph"/>, and <see cref="Sentence"/>
/// fixtures for isolated analyzer and ranker unit tests.
/// </summary>
public static class TestDocumentFactory
{
    public static AnalyzedDocument FromSingleSentenceTokens(string rawText, params Token[] tokens)
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(tokens);

        var indexed = new Token[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
            indexed[i] = tokens[i].WithIndices(i, 0);

        var sentences = new List<Sentence>();
        var paragraphs = new List<Paragraph>();

        if (indexed.Length > 0)
        {
            sentences.Add(new Sentence(0, 0, indexed, 0, indexed.Length));
            paragraphs.Add(new Paragraph(0, sentences, 0, 1, indexed, 0, indexed.Length));
        }

        return new AnalyzedDocument(
            new SourceText(rawText),
            rawText,
            SourceMap.Identity(rawText.Length),
            indexed,
            paragraphs,
            sentences);
    }

    public static AnalyzedDocument FromSingleSentenceWords(params string[] words)
    {
        ArgumentNullException.ThrowIfNull(words);

        if (words.Length == 0)
            return FromSingleSentenceTokens(string.Empty);

        var tokens = new List<Token>(words.Length * 2);
        int cursor = 0;

        for (int i = 0; i < words.Length; i++)
        {
            if (i > 0)
            {
                tokens.Add(new Token(" ", " ", TokenKind.Whitespace, new TextSpan(cursor, 1)));
                cursor++;
            }

            string word = words[i];
            tokens.Add(new Token(word, word.ToLowerInvariant(), TokenKind.Word, new TextSpan(cursor, word.Length)));
            cursor += word.Length;
        }

        string raw = string.Join(' ', words);
        return FromSingleSentenceTokens(raw, [.. tokens]);
    }
}
