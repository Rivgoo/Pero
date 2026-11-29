using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Pipeline;
using Pero.Engine.Arbitration;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.Pipeline.Stages;

namespace Pero.Engine.Pipeline;

/// <summary>
/// Composable fluent builder assembling a frozen <see cref="CompiledPipeline"/> from core primitives,
/// language analyzers, and optional language-specific extension stages.
/// </summary>
public sealed class LanguagePipelineBuilder
{
    private ITextNormalizer? _normalizer;
    private IPreTokenizer? _preTokenizer;
    private ILexer? _lexer;
    private LexiconCompoundResolver? _compoundResolver;
    private CompoundLookupPredicate? _compoundLookup;
    private IDocumentStructureBuilder? _structureBuilder;
    private IMorphologyEnricher? _morphologyEnricher;
    private ISpellChecker? _spellChecker;
    private IDiagnosticArbiter? _arbiter;

    private readonly List<IAnalysisComponent> _preSpellingAnalyzers = [];
    private readonly List<IAnalysisComponent> _postSpellingAnalyzers = [];
    private readonly List<IPipelineStage> _customPreMorphologyStages = [];
    private readonly List<IPipelineStage> _customPostMorphologyStages = [];

    public LanguagePipelineBuilder UseNormalizer(ITextNormalizer normalizer)
    {
        ArgumentNullException.ThrowIfNull(normalizer);
        _normalizer = normalizer;
        return this;
    }

    public LanguagePipelineBuilder UsePreTokenizer(IPreTokenizer preTokenizer)
    {
        ArgumentNullException.ThrowIfNull(preTokenizer);
        _preTokenizer = preTokenizer;
        return this;
    }

    public LanguagePipelineBuilder UseLexer(ILexer lexer)
    {
        ArgumentNullException.ThrowIfNull(lexer);
        _lexer = lexer;
        return this;
    }

    public LanguagePipelineBuilder UseCompoundResolver(
        LexiconCompoundResolver resolver,
        CompoundLookupPredicate isKnownCompound)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(isKnownCompound);

        _compoundResolver = resolver;
        _compoundLookup = isKnownCompound;
        return this;
    }

    public LanguagePipelineBuilder UseStructureBuilder(IDocumentStructureBuilder structureBuilder)
    {
        ArgumentNullException.ThrowIfNull(structureBuilder);
        _structureBuilder = structureBuilder;
        return this;
    }

    public LanguagePipelineBuilder UseMorphologyEnricher(IMorphologyEnricher morphologyEnricher)
    {
        ArgumentNullException.ThrowIfNull(morphologyEnricher);
        _morphologyEnricher = morphologyEnricher;
        return this;
    }

    public LanguagePipelineBuilder UseSpellChecker(ISpellChecker spellChecker)
    {
        ArgumentNullException.ThrowIfNull(spellChecker);
        _spellChecker = spellChecker;
        return this;
    }

    public LanguagePipelineBuilder UseArbiter(IDiagnosticArbiter arbiter)
    {
        ArgumentNullException.ThrowIfNull(arbiter);
        _arbiter = arbiter;
        return this;
    }

    public LanguagePipelineBuilder AddAnalyzer(IAnalysisComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);

        if (component is not ISentenceAnalyzer &&
            component is not IParagraphAnalyzer &&
            component is not IDocumentAnalyzer)
        {
            throw new ArgumentException(
                $"Analyzer '{component.Name}' must implement ISentenceAnalyzer, IParagraphAnalyzer, or IDocumentAnalyzer.",
                nameof(component));
        }

        if (component.Phase == AnalyzerPhase.PreSpelling)
            _preSpellingAnalyzers.Add(component);
        else
            _postSpellingAnalyzers.Add(component);

        return this;
    }

    public LanguagePipelineBuilder AddAnalyzers(IEnumerable<IAnalysisComponent> components)
    {
        ArgumentNullException.ThrowIfNull(components);

        foreach (IAnalysisComponent component in components)
            AddAnalyzer(component);

        return this;
    }

    public LanguagePipelineBuilder AddPreMorphologyStage(IPipelineStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        _customPreMorphologyStages.Add(stage);
        return this;
    }

    public LanguagePipelineBuilder AddPostMorphologyStage(IPipelineStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        _customPostMorphologyStages.Add(stage);
        return this;
    }

    public Result<CompiledPipeline> Build()
    {
        if (_preTokenizer is null)
            return EngineErrors.InvalidPipelineConfiguration("PreTokenizer is required.");

        if (_lexer is null)
            return EngineErrors.InvalidPipelineConfiguration("Lexer is required.");

        if (_structureBuilder is null)
            return EngineErrors.InvalidPipelineConfiguration("DocumentStructureBuilder is required.");

        var stages = new List<IPipelineStage>(12)
        {
            new NormalizationStage(_normalizer ?? new StandardTextNormalizer()),
            new PreTokenizationStage(_preTokenizer),
            new LexingStage(_lexer)
        };

        if (_compoundResolver is not null && _compoundLookup is not null)
            stages.Add(new CompoundResolutionStage(_compoundResolver, _compoundLookup));

        stages.Add(new DocumentStructureStage(_structureBuilder));

        for (int i = 0; i < _customPreMorphologyStages.Count; i++)
            stages.Add(_customPreMorphologyStages[i]);

        if (_morphologyEnricher is not null)
            stages.Add(new MorphologyStage(_morphologyEnricher));

        for (int i = 0; i < _customPostMorphologyStages.Count; i++)
            stages.Add(_customPostMorphologyStages[i]);

        stages.Add(new PreSpellingAnalysisStage(_preSpellingAnalyzers));

        if (_spellChecker is not null)
            stages.Add(new SpellCheckStage(_spellChecker));

        if (_postSpellingAnalyzers.Count > 0)
            stages.Add(new PostSpellingAnalysisStage(_postSpellingAnalyzers));

        stages.Add(new ArbitrationStage(_arbiter ?? new DiagnosticArbiter()));

        return Result<CompiledPipeline>.Ok(new CompiledPipeline(stages));
    }
}
