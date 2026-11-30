using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Resources;

namespace Pero.Core.Engine;

/// <summary>
/// Primary host-agnostic application facade exposing all Pero proofreading, incremental session,
/// inspection, and lexical capabilities.
/// </summary>
public interface IPeroEngine : IDisposable
{
    string EngineVersion { get; }

    Result RegisterLanguagePack(ILanguagePack languagePack);

    Task<Result<LanguageInitializationReport>> InitializeLanguageAsync(
        LanguageCode language,
        IResourceProvider resourceProvider,
        CancellationToken cancellationToken = default);

    bool IsLanguageInitialized(LanguageCode language);

    Result<AnalysisReport> Analyze(
        AnalysisCommand command,
        CancellationToken cancellationToken = default);

    Result<IncrementalAnalysisReport> AnalyzeIncremental(
        IncrementalAnalysisCommand command,
        CancellationToken cancellationToken = default);

    Result<InspectionReport> Inspect(
        InspectionCommand command,
        CancellationToken cancellationToken = default);

    Result<MorphologyLookupReport> LookupWord(LanguageCode language, string word);

    Result<ParadigmReport> GenerateParadigm(LanguageCode language, string lemma);

    EngineCatalog GetCatalog();

    Result ConfigureUserLexicon(LanguageCode language, IUserLexicon userLexicon);
}
