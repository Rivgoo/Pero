using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Observability;

namespace Pero.Core.Languages;

/// <summary>
/// Compiled, immutable, thread-safe runtime instance materialized once from an <see cref="ILanguagePack"/>.
/// </summary>
public interface ILanguageRuntime : IDisposable
{
    LanguageMetadata Metadata { get; }
    IReadOnlyDictionary<RuleId, RuleDescriptor> RuleCatalog { get; }
    IReadOnlyList<EngineWarning> InitializationWarnings { get; }

    Result<AnalysisReport> ExecuteAnalysis(
        AnalysisCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken);

    Result<IncrementalAnalysisReport> ExecuteIncrementalAnalysis(
        IncrementalAnalysisCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken);

    Result<InspectionReport> ExecuteInspection(
        InspectionCommand command,
        IUserLexicon? userLexicon,
        IPeroLogger logger,
        CancellationToken cancellationToken);

    Result<MorphologyLookupReport> LookupWord(string word);

    Result<ParadigmReport> GenerateParadigm(string lemma);
}
