using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class MorphologyStage : IPipelineStage
{
    private readonly IMorphologyEnricher _enricher;

    public MorphologyStage(IMorphologyEnricher enricher)
    {
        ArgumentNullException.ThrowIfNull(enricher);
        _enricher = enricher;
    }

    internal IMorphologyEnricher Enricher => _enricher;

    public string Name => "Morphology";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        AnalysisExecutionContext? execCtx = context as AnalysisExecutionContext;
        if (execCtx?.SentenceScopeMask is not null)
            context.Document.Annotations.SetLayer(execCtx.SentenceScopeMask);

        _enricher.Enrich(context.Document, context.UserLexicon, context.Telemetry, context.CancellationToken);

        if (execCtx?.ExternalSessionVocabulary is not null &&
            context.Document.Annotations.TryGetLayer<ISessionVocabularyLayer>(out ISessionVocabularyLayer? localLayer))
        {
            context.Document.Annotations.SetLayer<ISessionVocabularyLayer>(
                new CompositeSessionVocabularyLayer(localLayer, execCtx.ExternalSessionVocabulary));
        }
    }

    private sealed class CompositeSessionVocabularyLayer(
        ISessionVocabularyLayer primary,
        ISessionVocabularyLayer secondary) : ISessionVocabularyLayer
    {
        public string LayerId => primary.LayerId;
        public int ValidWordCount => primary.ValidWordCount + secondary.ValidWordCount;

        public bool ContainsValidWord(string normalizedWord) =>
            primary.ContainsValidWord(normalizedWord) || secondary.ContainsValidWord(normalizedWord);
    }
}
