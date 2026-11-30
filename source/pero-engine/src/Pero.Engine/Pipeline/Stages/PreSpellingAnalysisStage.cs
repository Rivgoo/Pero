using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Observability;
using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

/// <summary>
/// Executes <see cref="AnalyzerPhase.PreSpelling"/> document, paragraph, and sentence analyzers
/// and publishes claimed artifact spans so spell-checking can skip already-explained tokens.
/// </summary>
public sealed class PreSpellingAnalysisStage : IPipelineStage
{
    private readonly IReadOnlyList<IAnalysisComponent> _components;

    public PreSpellingAnalysisStage(IEnumerable<IAnalysisComponent> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        _components = components.ToArray();
    }

    internal IReadOnlyList<IAnalysisComponent> Components => _components;

    public string Name => "PreSpellingAnalysis";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_components.Count > 0)
            AnalyzerStageExecutor.ExecuteComponents(_components, context);

        if (context is AnalysisExecutionContext internalContext)
            internalContext.PublishClaimLayer();
        else
            context.Document.Annotations.SetLayer<IArtifactClaimLayer>(new EmptyArtifactClaimLayer());
    }

    private sealed class EmptyArtifactClaimLayer : IArtifactClaimLayer
    {
        public string LayerId => "pero.artifact-claims";
        public IReadOnlyList<Core.Text.TextSpan> ClaimedSpans => [];
        public bool IsClaimed(Core.Text.TextSpan span) => false;
    }
}

internal static class AnalyzerStageExecutor
{
    public static void ExecuteComponents(IReadOnlyList<IAnalysisComponent> components, IPipelineContext context)
    {
        AnalyzedDocument document = context.Document;
        IReadOnlyList<Paragraph> paragraphs = document.Paragraphs;
        IReadOnlyList<Sentence> sentences = document.Sentences;

        for (int i = 0; i < components.Count; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            IAnalysisComponent component = components[i];
            if (!HasAnyEnabledRule(component, context.Profile))
                continue;

            using TelemetryScope scope = context.Telemetry.Measure($"Analyzer.{component.Name}");

            if (component is IDocumentAnalyzer docAnalyzer)
                docAnalyzer.Analyze(document, context, context.Collector);

            if (component is IParagraphAnalyzer paragraphAnalyzer)
            {
                for (int p = 0; p < paragraphs.Count; p++)
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    if (!context.ShouldAnalyzeParagraph(p))
                        continue;

                    paragraphAnalyzer.Analyze(paragraphs[p], context, context.Collector);
                }
            }

            if (component is ISentenceAnalyzer sentenceAnalyzer)
            {
                for (int s = 0; s < sentences.Count; s++)
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    if (!context.ShouldAnalyzeSentence(s))
                        continue;

                    sentenceAnalyzer.Analyze(sentences[s], context, context.Collector);
                }
            }
        }
    }

    private static bool HasAnyEnabledRule(IAnalysisComponent component, AnalysisProfile profile)
    {
        foreach (RuleDescriptor rule in component.SupportedRules)
        {
            if (profile.IsRuleEnabled(rule))
                return true;
        }

        return false;
    }
}
