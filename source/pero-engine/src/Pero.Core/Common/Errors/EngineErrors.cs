using System.Globalization;

namespace Pero.Core.Common.Errors;

/// <summary>
/// Centralized catalog of strongly-typed domain and engine errors.
/// </summary>
public static class EngineErrors
{
    public static Error InvalidLanguageCode(string rawCode) =>
        Error.Validation(
            "Language.InvalidCode",
            string.Create(CultureInfo.InvariantCulture, $"The language code '{rawCode}' is not a valid BCP-47 tag."),
            new Dictionary<string, object>(StringComparer.Ordinal) { ["languageCode"] = rawCode });

    public static Error LanguageNotSupported(string languageCode) =>
        Error.NotFound(
            "Language.NotSupported",
            string.Create(CultureInfo.InvariantCulture, $"Language '{languageCode}' is not registered with the engine."),
            new Dictionary<string, object>(StringComparer.Ordinal) { ["languageCode"] = languageCode });

    public static Error LanguageNotInitialized(string languageCode) =>
        Error.NotInitialized(
            "Language.NotInitialized",
            string.Create(CultureInfo.InvariantCulture, $"Language runtime for '{languageCode}' has not been initialized."),
            new Dictionary<string, object>(StringComparer.Ordinal) { ["languageCode"] = languageCode });

    public static Error DuplicateLanguagePack(string languageCode) =>
        Error.Conflict(
            "Language.DuplicatePack",
            string.Create(CultureInfo.InvariantCulture, $"A language pack for '{languageCode}' is already registered."),
            new Dictionary<string, object>(StringComparer.Ordinal) { ["languageCode"] = languageCode });

    public static Error MissingResource(string resourceKey) =>
        Error.ResourceUnavailable(
            "Resource.Missing",
            string.Create(CultureInfo.InvariantCulture, $"Required resource '{resourceKey}' could not be located."),
            new Dictionary<string, object>(StringComparer.Ordinal) { ["resourceKey"] = resourceKey });

    public static Error ResourceReadFailed(string resourceKey, string reason) =>
        Error.ResourceUnavailable(
            "Resource.ReadFailed",
            string.Create(CultureInfo.InvariantCulture, $"Failed to read resource '{resourceKey}': {reason}"),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["resourceKey"] = resourceKey,
                ["reason"] = reason
            });

    public static Error CorruptedBinary(string artifactName, string reason) =>
        Error.Format(
            "Format.CorruptedBinary",
            string.Create(CultureInfo.InvariantCulture, $"Binary artifact '{artifactName}' is corrupted: {reason}"),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["artifact"] = artifactName,
                ["reason"] = reason
            });

    public static Error UnsupportedBinaryVersion(string artifactName, int actualVersion, int expectedVersion) =>
        Error.Format(
            "Format.UnsupportedVersion",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Binary artifact '{artifactName}' version {actualVersion} is unsupported (expected version {expectedVersion})."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["artifact"] = artifactName,
                ["actualVersion"] = actualVersion,
                ["expectedVersion"] = expectedVersion
            });

    public static Error ChecksumMismatch(string artifactName, uint expectedCrc, uint actualCrc) =>
        Error.Format(
            "Format.ChecksumMismatch",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Checksum mismatch in '{artifactName}': expected 0x{expectedCrc:X8}, got 0x{actualCrc:X8}."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["artifact"] = artifactName,
                ["expectedCrc"] = expectedCrc,
                ["actualCrc"] = actualCrc
            });

    public static Error InvalidAssetSchema(string assetKey, string reason) =>
        Error.Format(
            "Format.InvalidAssetSchema",
            string.Create(CultureInfo.InvariantCulture, $"Linguistic asset '{assetKey}' failed schema validation: {reason}"),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["assetKey"] = assetKey,
                ["reason"] = reason
            });

    public static Error InvalidPipelineConfiguration(string detail) =>
        Error.Validation(
            "Pipeline.InvalidConfiguration",
            "Pipeline configuration is invalid: {0}",
            detail);

    public static Error WordNotFound(string word, string languageCode) =>
        Error.NotFound(
            "Lexicon.WordNotFound",
            string.Create(CultureInfo.InvariantCulture, $"Word '{word}' was not found in the '{languageCode}' lexicon."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["word"] = word,
                ["languageCode"] = languageCode
            });

    public static Error LemmaNotFound(string lemma, string languageCode) =>
        Error.NotFound(
            "Lexicon.LemmaNotFound",
            string.Create(CultureInfo.InvariantCulture, $"Lemma '{lemma}' was not found in the '{languageCode}' lexicon."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["lemma"] = lemma,
                ["languageCode"] = languageCode
            });

    public static Error AnalysisCancelled() =>
        Error.Cancelled(
            "Engine.AnalysisCancelled",
            "The analysis operation was cancelled prior to completion.");

    public static Error ExecutionTimeout(string component, double timeoutMs) =>
        Error.Timeout(
            "Engine.ExecutionTimeout",
            string.Create(CultureInfo.InvariantCulture, $"Component '{component}' exceeded the execution budget of {timeoutMs} ms."),
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["component"] = component,
                ["timeoutMs"] = timeoutMs
            });

    public static Error EngineDisposed() =>
        Error.NotInitialized(
            "Engine.Disposed",
            "The engine instance has been disposed.");

    public static Error InternalFailure(string detail) =>
        Error.Failure(
            "Engine.InternalFailure",
            "An unexpected internal error occurred: {0}",
            detail);
}
