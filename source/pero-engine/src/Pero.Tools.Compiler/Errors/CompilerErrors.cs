using System.Globalization;
using Pero.Core.Common.Errors;

namespace Pero.Tools.Compiler.Errors;

/// <summary>
/// Centralized catalog of structured validation, format-limit, and I/O errors emitted during offline compilation.
/// </summary>
public static class CompilerErrors
{
    public static Error EmptyDictionarySource() =>
        Error.Validation(
            "Compiler.EmptyDictionarySource",
            "Dictionary input stream produced zero valid morphological entries.");

    public static Error MalformedDictionaryLine(int lineNumber, string linePreview) =>
        Error.Format(
            "Compiler.MalformedDictionaryLine",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Dictionary line {lineNumber} does not contain at least 3 whitespace-separated fields: '{linePreview}'."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["lineNumber"] = lineNumber,
                ["preview"] = linePreview
            });

    public static Error CutLengthExceeded(string form, int cutLength, int maxCutLength) =>
        Error.Format(
            "Compiler.CutLengthExceeded",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Form '{form}' requires cut length {cutLength}, exceeding maximum allowed {maxCutLength}."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["form"] = form,
                ["cutLength"] = cutLength,
                ["maxCutLength"] = maxCutLength
            });

    public static Error SuffixLengthExceeded(string suffix, int suffixLength, int maxSuffixLength) =>
        Error.Format(
            "Compiler.SuffixLengthExceeded",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Suffix '{suffix}' has length {suffixLength}, exceeding maximum allowed {maxSuffixLength}."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["suffix"] = suffix,
                ["suffixLength"] = suffixLength,
                ["maxSuffixLength"] = maxSuffixLength
            });

    public static Error UnpairedSurrogateInSuffix(string suffix) =>
        Error.Format(
            "Compiler.UnpairedSurrogateInSuffix",
            "Suffix '{0}' contains invalid UTF-16 surrogate code units.",
            suffix);

    public static Error RuleLimitExceeded(string ruleKind, int maxCount) =>
        Error.Format(
            "Compiler.RuleLimitExceeded",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Number of unique {ruleKind} morphology rules exceeds format maximum ({maxCount})."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ruleKind"] = ruleKind,
                ["maxCount"] = maxCount
            });

    public static Error ParadigmLimitExceeded(int maxCount) =>
        Error.Format(
            "Compiler.ParadigmLimitExceeded",
            "Number of unique morphological paradigms exceeds format maximum ({0}).",
            maxCount);

    public static Error TagLimitExceeded(int maxCount) =>
        Error.Format(
            "Compiler.TagLimitExceeded",
            "Number of unique morphological tagsets exceeds format maximum ({0}).",
            maxCount);

    public static Error NodeArcLimitExceeded(int arcCount, int maxArcCount) =>
        Error.Format(
            "Compiler.NodeArcLimitExceeded",
            string.Create(
                CultureInfo.InvariantCulture,
                $"FST node has {arcCount} outgoing arcs, exceeding single-byte format limit ({maxArcCount})."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["arcCount"] = arcCount,
                ["maxArcCount"] = maxArcCount
            });

    public static Error FstOffsetOverflow(string graphName, long byteOffset) =>
        Error.Format(
            "Compiler.FstOffsetOverflow",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Serialized {graphName} FST size ({byteOffset} bytes) exceeds 32-bit unsigned offset capacity."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["graph"] = graphName,
                ["byteOffset"] = byteOffset
            });

    public static Error ForwardRuleListOverflow(int ruleCount, int maxCount) =>
        Error.Format(
            "Compiler.ForwardRuleListOverflow",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Single word form references {ruleCount} rules, exceeding 16-bit limit ({maxCount})."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ruleCount"] = ruleCount,
                ["maxCount"] = maxCount
            });

    public static Error ParadigmRuleListOverflow(int ruleCount, int maxCount) =>
        Error.Format(
            "Compiler.ParadigmRuleListOverflow",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Paradigm contains {ruleCount} reverse rules, exceeding 16-bit limit ({maxCount})."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ruleCount"] = ruleCount,
                ["maxCount"] = maxCount
            });

    public static Error EmptyFstRoot(string graphName) =>
        Error.Format(
            "Compiler.EmptyFstRoot",
            "Cannot serialize dictionary because the {0} FST root was not built.",
            graphName);

    public static Error EmptyCorpus() =>
        Error.Validation(
            "Compiler.EmptyCorpus",
            "At least one corpus file path must be provided to build an N-gram model.");

    public static Error NonReadableStream() =>
        Error.Validation(
            "Compiler.NonReadableStream",
            "Source input stream must support reading.");

    public static Error NonWritableStream() =>
        Error.Validation(
            "Compiler.NonWritableStream",
            "Target output stream must support writing.");

    public static Error IoFailure(string context, string reason) =>
        Error.ResourceUnavailable(
            "Compiler.IoFailure",
            string.Create(CultureInfo.InvariantCulture, $"Compiler I/O failure during '{context}': {reason}"),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["context"] = context,
                ["reason"] = reason
            });
}
