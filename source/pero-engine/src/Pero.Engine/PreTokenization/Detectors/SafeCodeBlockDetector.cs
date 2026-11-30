using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.PreTokenization.Detectors;

/// <summary>
/// Linear-time, ReDoS-immune inline code detector combining <see cref="RegexOptions.NonBacktracking"/>
/// syntax triggers, balanced brace scanning, ASCII-gated signal filtering, and single-pass HTML/XML tag scanning.
/// </summary>
public sealed partial class SafeCodeBlockDetector : ITextFragmentDetector
{
    private const int MaxBlockScanChars = 4096;
    private const int MaxHtmlNestingDepth = 64;

    private static readonly SearchValues<char> _anyCodeTrigger =
        SearchValues.Create("{}()<>;:=$.@#|/\\");

    private static readonly SearchValues<char> _strongInlineTriggers =
        SearchValues.Create("=$@|");

    private static readonly SearchValues<char> _braceHeaderTriggers = SearchValues.Create("{");
    private static readonly SearchValues<char> _angleTriggers = SearchValues.Create("<");

    public int Priority => 100;
    public EntityKind EntityKind => EntityKind.CodeSnippet;

    public void Detect(ReadOnlySpan<char> text, ICollection<TextFragment> destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();

        if (text.IsEmpty)
            return;

        bool hasKeyword = ContainsKeywordIndicator(text);
        if (!text.ContainsAny(_anyCodeTrigger) && !hasKeyword)
            return;

        var candidates = new List<TextSpan>();

        if (text.ContainsAny(_braceHeaderTriggers) && text.Contains('}'))
            CollectBraceConstructs(text, candidates, cancellationToken);

        if (text.ContainsAny(_angleTriggers) &&
            (text.Contains("</", StringComparison.Ordinal) || text.Contains("/>", StringComparison.Ordinal)))
        {
            CollectHtmlXmlBlocks(text, candidates, cancellationToken);
        }

        if (HasSqlSignal(text))
            CollectRegexMatches(text, SqlStatementPattern(), candidates, cancellationToken);

        if (hasKeyword || HasInlineCodeSignal(text))
            CollectRegexMatches(text, InlineCodePatterns(), candidates, cancellationToken);

        if (candidates.Count == 0)
            return;

        candidates.Sort(static (a, b) =>
        {
            int startCmp = a.Start.CompareTo(b.Start);
            return startCmp != 0 ? startCmp : b.Length.CompareTo(a.Length);
        });

        int occupiedEnd = 0;
        foreach (TextSpan span in candidates)
        {
            if (span.Start < occupiedEnd || span.Length == 0)
                continue;

            string slice = text.Slice(span.Start, span.Length).ToString();
            destination.Add(new TextFragment(slice, FragmentKind.ProtectedEntity, span, EntityKind.CodeSnippet));
            occupiedEnd = span.End;
        }
    }

    private static bool HasSqlSignal(ReadOnlySpan<char> text) =>
        text.Contains(';') &&
        (text.Contains("SELECT", StringComparison.Ordinal) ||
         text.Contains("INSERT", StringComparison.Ordinal) ||
         text.Contains("UPDATE", StringComparison.Ordinal) ||
         text.Contains("DELETE", StringComparison.Ordinal) ||
         text.Contains("DROP", StringComparison.Ordinal));

    private static bool HasInlineCodeSignal(ReadOnlySpan<char> text)
    {
        if (text.ContainsAny(_strongInlineTriggers))
            return true;

        if (text.Contains("=>", StringComparison.Ordinal) || text.Contains(":=", StringComparison.Ordinal))
            return true;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (c == '.' && i > 0 && i + 1 < text.Length &&
                IsAsciiIdentChar(text[i - 1]) && IsAsciiIdentStart(text[i + 1]))
            {
                return true;
            }

            if (c == ':' && i > 0 && IsAsciiIdentChar(text[i - 1]))
                return true;

            if (c == ';' && ContainsInlineStatementDecl(text))
                return true;
        }

        return false;
    }

    private static bool ContainsInlineStatementDecl(ReadOnlySpan<char> text) =>
        text.Contains('[') ||
        text.Contains("var ", StringComparison.Ordinal) ||
        text.Contains("let ", StringComparison.Ordinal) ||
        text.Contains("const ", StringComparison.Ordinal) ||
        text.Contains("int ", StringComparison.Ordinal) ||
        text.Contains("string ", StringComparison.Ordinal) ||
        text.Contains("bool ", StringComparison.Ordinal) ||
        text.Contains("double ", StringComparison.Ordinal) ||
        text.Contains("float ", StringComparison.Ordinal) ||
        text.Contains("char ", StringComparison.Ordinal) ||
        text.Contains("auto ", StringComparison.Ordinal) ||
        text.Contains("val ", StringComparison.Ordinal) ||
        text.Contains("local ", StringComparison.Ordinal);

    private static bool ContainsKeywordIndicator(ReadOnlySpan<char> text) =>
        text.Contains("def ", StringComparison.Ordinal) ||
        text.Contains("data class ", StringComparison.Ordinal) ||
        text.Contains("MOV ", StringComparison.Ordinal) ||
        text.Contains("XOR ", StringComparison.Ordinal) ||
        text.Contains("SUB ", StringComparison.Ordinal) ||
        text.Contains("INT ", StringComparison.Ordinal) ||
        text.Contains("PUSH ", StringComparison.Ordinal) ||
        text.Contains("POP ", StringComparison.Ordinal) ||
        text.Contains("npm ", StringComparison.Ordinal) ||
        text.Contains("dotnet ", StringComparison.Ordinal) ||
        text.Contains("git ", StringComparison.Ordinal) ||
        text.Contains("docker ", StringComparison.Ordinal) ||
        text.Contains("cargo ", StringComparison.Ordinal) ||
        text.Contains("pip ", StringComparison.Ordinal) ||
        text.Contains("yarn ", StringComparison.Ordinal);

    private static void CollectBraceConstructs(
        ReadOnlySpan<char> text,
        List<TextSpan> candidates,
        CancellationToken cancellationToken)
    {
        try
        {
            int cursor = 0;
            foreach (ValueMatch match in BraceBlockHeaderPattern().EnumerateMatches(text))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (match.Index < cursor)
                    continue;

                int openBrace = text.Slice(match.Index, match.Length).LastIndexOf('{');
                if (openBrace < 0)
                    continue;

                int blockStart = match.Index;
                if (text[blockStart] != '{' && char.IsWhiteSpace(text[blockStart]))
                    blockStart++;

                int absOpenBrace = match.Index + openBrace;
                int closeBrace = FindMatchingBrace(text, absOpenBrace);
                if (closeBrace < 0)
                    continue;

                int end = ExtendCStyleElseChains(text, closeBrace + 1);
                candidates.Add(TextSpan.FromBounds(blockStart, end));
                cursor = end;
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }
    }

    private static int ExtendCStyleElseChains(ReadOnlySpan<char> text, int afterBraceIndex)
    {
        int currentEnd = afterBraceIndex;

        while (currentEnd < text.Length)
        {
            int scan = currentEnd;
            while (scan < text.Length && char.IsWhiteSpace(text[scan]))
                scan++;

            if (!text[scan..].StartsWith("else", StringComparison.Ordinal))
                break;

            int afterElse = scan + 4;
            if (afterElse < text.Length && char.IsLetterOrDigit(text[afterElse]))
                break;

            while (afterElse < text.Length && char.IsWhiteSpace(text[afterElse]))
                afterElse++;

            if (text[afterElse..].StartsWith("if", StringComparison.Ordinal))
            {
                int afterIf = afterElse + 2;
                while (afterIf < text.Length && char.IsWhiteSpace(text[afterIf]))
                    afterIf++;

                if (afterIf >= text.Length || text[afterIf] != '(')
                    break;

                int closeParen = FindMatchingDelimiter(text, afterIf, '(', ')');
                if (closeParen < 0)
                    break;

                afterElse = closeParen + 1;
                while (afterElse < text.Length && char.IsWhiteSpace(text[afterElse]))
                    afterElse++;
            }

            if (afterElse >= text.Length || text[afterElse] != '{')
                break;

            int closeElseBrace = FindMatchingBrace(text, afterElse);
            if (closeElseBrace < 0)
                break;

            currentEnd = closeElseBrace + 1;
        }

        return currentEnd;
    }

    private static int FindMatchingBrace(ReadOnlySpan<char> text, int openIndex) =>
        FindMatchingDelimiter(text, openIndex, '{', '}');

    private static int FindMatchingDelimiter(ReadOnlySpan<char> text, int openIndex, char openChar, char closeChar)
    {
        int depth = 0;
        int limit = Math.Min(text.Length, openIndex + MaxBlockScanChars);
        bool inDoubleQuote = false;
        bool inSingleQuote = false;

        for (int i = openIndex; i < limit; i++)
        {
            char c = text[i];

            if (c == '\\' && (inDoubleQuote || inSingleQuote) && i + 1 < limit)
            {
                i++;
                continue;
            }

            if (c == '"' && !inSingleQuote)
            {
                inDoubleQuote = !inDoubleQuote;
                continue;
            }

            if (c == '\'' && !inDoubleQuote)
            {
                inSingleQuote = !inSingleQuote;
                continue;
            }

            if (inDoubleQuote || inSingleQuote)
                continue;

            if (c == openChar)
                depth++;
            else if (c == closeChar)
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    private static void CollectHtmlXmlBlocks(
        ReadOnlySpan<char> text,
        List<TextSpan> candidates,
        CancellationToken cancellationToken)
    {
        var openStack = new List<HtmlOpenTagFrame>(16);
        int i = 0;

        while (i < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int openLt = text[i..].IndexOf('<');
            if (openLt < 0)
                break;

            int tagStart = i + openLt;
            int afterLt = tagStart + 1;
            if (afterLt >= text.Length)
                break;

            if (text[afterLt] == '/')
            {
                int nameStart = afterLt + 1;
                if (nameStart >= text.Length || !char.IsAsciiLetter(text[nameStart]))
                {
                    i = afterLt;
                    continue;
                }

                int nameEnd = nameStart + 1;
                while (nameEnd < text.Length && IsAsciiTagNameChar(text[nameEnd]))
                    nameEnd++;

                int scanGt = nameEnd;
                while (scanGt < text.Length && char.IsWhiteSpace(text[scanGt]))
                    scanGt++;

                if (scanGt >= text.Length || text[scanGt] != '>')
                {
                    i = afterLt;
                    continue;
                }

                ReadOnlySpan<char> closingName = text[nameStart..nameEnd];
                for (int s = openStack.Count - 1; s >= 0; s--)
                {
                    HtmlOpenTagFrame frame = openStack[s];
                    ReadOnlySpan<char> openName = text.Slice(frame.NameStart, frame.NameLength);
                    if (!openName.Equals(closingName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    int blockEnd = scanGt + 1;
                    if (blockEnd - frame.TagStart <= MaxBlockScanChars)
                        candidates.Add(TextSpan.FromBounds(frame.TagStart, blockEnd));

                    openStack.RemoveRange(s, openStack.Count - s);
                    break;
                }

                i = scanGt + 1;
                continue;
            }

            if (!IsAsciiLowerLetter(text[afterLt]))
            {
                i = afterLt;
                continue;
            }

            int openNameStart = afterLt;
            int openNameEnd = openNameStart + 1;
            while (openNameEnd < text.Length && IsAsciiTagNameChar(text[openNameEnd]))
                openNameEnd++;

            if (openNameEnd >= text.Length ||
                (text[openNameEnd] != '>' && text[openNameEnd] != '/' && !char.IsWhiteSpace(text[openNameEnd])))
            {
                i = afterLt;
                continue;
            }

            int gtIndex = FindTagCloseBracket(text, openNameEnd);
            if (gtIndex < 0)
            {
                i = afterLt;
                continue;
            }

            if (text[gtIndex - 1] == '/')
            {
                if (openStack.Count == 0)
                    candidates.Add(TextSpan.FromBounds(tagStart, gtIndex + 1));

                i = gtIndex + 1;
                continue;
            }

            if (openStack.Count >= MaxHtmlNestingDepth)
                openStack.RemoveAt(0);

            openStack.Add(new HtmlOpenTagFrame(tagStart, openNameStart, openNameEnd - openNameStart));
            i = gtIndex + 1;
        }
    }

    private static int FindTagCloseBracket(ReadOnlySpan<char> text, int start)
    {
        int limit = Math.Min(text.Length, start + 512);
        bool inDoubleQuote = false;
        bool inSingleQuote = false;

        for (int i = start; i < limit; i++)
        {
            char c = text[i];
            if (c == '"' && !inSingleQuote)
                inDoubleQuote = !inDoubleQuote;
            else if (c == '\'' && !inDoubleQuote)
                inSingleQuote = !inSingleQuote;
            else if (c == '>' && !inDoubleQuote && !inSingleQuote)
                return i;
        }

        return -1;
    }

    private static void CollectRegexMatches(
        ReadOnlySpan<char> text,
        Regex regex,
        List<TextSpan> candidates,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (ValueMatch match in regex.EnumerateMatches(text))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (match.Length > 0)
                    candidates.Add(new TextSpan(match.Index, match.Length));
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }
    }

    private static bool IsAsciiIdentStart(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_';
    private static bool IsAsciiIdentChar(char c) => IsAsciiIdentStart(c) || c is >= '0' and <= '9';
    private static bool IsAsciiLowerLetter(char c) => c is >= 'a' and <= 'z';
    private static bool IsAsciiTagNameChar(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9');

    private readonly record struct HtmlOpenTagFrame(int TagStart, int NameStart, int NameLength);

    [GeneratedRegex(
        @"(?:\b(?:if|for|while|switch|catch)\s*\([^()\r\n]{0,200}\)\s*\{|\bmatch\s+[^{}\r\n]{1,120}\s*\{|\b(?:function|void|class|struct|interface|namespace|enum|func|sub)\s+[a-zA-Z_]\w*\s*(?:\([^()\r\n]{0,200}\)|:[^{}\r\n]{1,120})?\s*\{|(?:\b[a-zA-Z0-9_]+\.[a-zA-Z_]\w*|\.[a-zA-Z_-]+|#[a-zA-Z0-9_-]+)\s*\{|(?:^|[\s(])\{\s*""[a-zA-Z0-9_]+""\s*:|\b(?:var|let|const|int|string|bool|double|float|char|auto|val|local)\s+[a-zA-Z_]\w*\s*(?::\s*[a-zA-Z0-9_<>\[\]?]+)?\s*=\s*\{)",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex BraceBlockHeaderPattern();

    [GeneratedRegex(
        @"\b(?:SELECT\b[\s\S]{1,400}?\bFROM\b|INSERT\s+INTO\b|UPDATE\b[\s\S]{1,200}?\bSET\b|DELETE\s+FROM\b|DROP\s+(?:TABLE|DATABASE|INDEX|VIEW)\b)[\s\S]{1,400}?;",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex SqlStatementPattern();

    [GeneratedRegex(
        @"(?:\bdata\s+class\s+[a-zA-Z_]\w*\s*\([^()\r\n]*\)|\bdef\s+[a-zA-Z_]\w*\([^()\r\n]*\):[ \t]*(?:\r?\n[ \t]+[^\r\n]+)+|(?:\([^()\r\n]{0,120}\)|[a-zA-Z_]\w*)\s*=>\s*(?:\{[^\r\n{}]*\}|[^;\r\n]+;?)|\b(?:var|let|const|int|string|bool|double|float|char|auto|val|local)\s+[a-zA-Z_]\w*\s*(?::\s*[a-zA-Z0-9_<>\[\]?]+)?\s*(?:=\s*[^;\r\n{}]+|;)(?:\s*[a-zA-Z_]\w*\s*(?::=|=>|=)\s*[^;\r\n]+;)*|\b(?:npm|pip|yarn|docker|git|cargo|dotnet)\s+[a-z-]+[^\r\n]*|\$[a-zA-Z_]\w*\s*=\s*[^;\r\n]+;|\b[a-zA-Z0-9_]+\.[a-zA-Z_]\w*\s*(?:\([^()\r\n]*\)|\{[^{}\r\n]*\})[^;\r\n]*;?|\[[a-zA-Z_]\w*\s+[a-zA-Z_]\w*(?::[^\r\n\]]*)?\];|\b[a-zA-Z_]\w*\s*(?::=|=>)\s*[^;\r\n]+;?|\b(?:MOV|XOR|SUB|INT|PUSH|POP)\s+[a-zA-Z0-9]+(?:,\s*[a-zA-Z0-9]+)*(?:\s*;\s*(?:MOV|XOR|SUB|INT|PUSH|POP)[^\r\n]*)*|\bdo\s*\|[^|\r\n]*\|[\s\S]{0,400}?\bend\b|@[A-Z][a-zA-Z0-9_]*(?:\([^()\r\n]*\))?|^[a-zA-Z0-9_]+:[ \t]*\r?\n(?:[ \t]{2,}[a-zA-Z0-9_]+:[^\r\n]*(?:\r?\n|$))+)",
        RegexOptions.Multiline | RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex InlineCodePatterns();
}
