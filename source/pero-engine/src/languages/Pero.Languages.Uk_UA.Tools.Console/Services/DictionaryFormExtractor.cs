using System.Globalization;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Tools.Compiler.Errors;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

/// <summary>
/// Streams column 1 (surface forms) from raw morphological dictionaries into a normalized lookup set
/// so <see cref="CorpusAnalyzer"/> can discard OOV noise with zero heap allocations.
/// </summary>
public static class DictionaryFormExtractor
{
    private const int StreamBufferBytes = 1024 * 1024;
    private const int StackNormalizeLimit = 256;

    public static Result<HashSet<string>> ExtractForms(
        string dictionaryPath,
        bool lowercaseEntries,
        bool normalizeApostrophes,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dictionaryPath);

        if (!File.Exists(dictionaryPath))
            return EngineErrors.MissingResource(dictionaryPath);

        CultureInfo culture = UkrainianLexer.UkCulture;
        StringComparer comparer = lowercaseEntries ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var forms = new HashSet<string>(comparer);
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup = forms.GetAlternateLookup<ReadOnlySpan<char>>();

        Span<char> scratch = stackalloc char[StackNormalizeLimit];

        try
        {
            using var fs = new FileStream(
                dictionaryPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                StreamBufferBytes,
                FileOptions.SequentialScan);
            using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, StreamBufferBytes);

            int lineNo = 0;
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if ((++lineNo & 0x3FFF) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (!TryExtractFirstField(line.AsSpan(), out ReadOnlySpan<char> rawForm))
                    continue;

                ReadOnlySpan<char> normalized = NormalizeSpan(
                    rawForm,
                    scratch,
                    lowercaseEntries,
                    normalizeApostrophes,
                    culture,
                    out string? heapFallback);

                if (!normalized.IsEmpty && !lookup.Contains(normalized))
                    lookup.Add(heapFallback ?? normalized.ToString());
            }

            return Result<HashSet<string>>.Ok(forms);
        }
        catch (OperationCanceledException)
        {
            return EngineErrors.AnalysisCancelled();
        }
        catch (IOException ex)
        {
            return CompilerErrors.IoFailure(dictionaryPath, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return CompilerErrors.IoFailure(dictionaryPath, ex.Message);
        }
    }

    private static bool TryExtractFirstField(ReadOnlySpan<char> line, out ReadOnlySpan<char> form)
    {
        int start = 0;
        while (start < line.Length && char.IsWhiteSpace(line[start]))
            start++;

        if (start >= line.Length)
        {
            form = default;
            return false;
        }

        int end = start;
        while (end < line.Length && !char.IsWhiteSpace(line[end]))
            end++;

        form = line[start..end];
        return !form.IsEmpty;
    }

    private static ReadOnlySpan<char> NormalizeSpan(
        ReadOnlySpan<char> raw,
        Span<char> scratch,
        bool lowercase,
        bool normalizeApostrophes,
        CultureInfo culture,
        out string? heapFallback)
    {
        heapFallback = null;
        bool needsTransform = false;

        foreach (char c in raw)
        {
            if ((lowercase && char.IsUpper(c)) || (normalizeApostrophes && c is '’' or 'ʼ'))
            {
                needsTransform = true;
                break;
            }
        }

        if (!needsTransform)
            return raw;

        if (raw.Length <= scratch.Length)
        {
            int written;
            if (lowercase)
            {
                written = raw.ToLower(scratch, culture);
                if (written < 0)
                    return NormalizeViaHeap(raw, lowercase, normalizeApostrophes, culture, out heapFallback);
            }
            else
            {
                raw.CopyTo(scratch);
                written = raw.Length;
            }

            if (normalizeApostrophes)
            {
                for (int i = 0; i < written; i++)
                {
                    if (scratch[i] is '’' or 'ʼ')
                        scratch[i] = '\'';
                }
            }

            return scratch[..written];
        }

        return NormalizeViaHeap(raw, lowercase, normalizeApostrophes, culture, out heapFallback);
    }

    private static ReadOnlySpan<char> NormalizeViaHeap(
        ReadOnlySpan<char> raw,
        bool lowercase,
        bool normalizeApostrophes,
        CultureInfo culture,
        out string? heapFallback)
    {
        string value = lowercase ? raw.ToString().ToLower(culture) : raw.ToString();
        if (normalizeApostrophes)
            value = value.Replace('’', '\'').Replace('ʼ', '\'');

        heapFallback = value;
        return value.AsSpan();
    }
}
