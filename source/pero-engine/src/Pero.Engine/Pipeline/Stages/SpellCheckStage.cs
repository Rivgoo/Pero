using Pero.Core.Diagnostics;
using Pero.Core.Pipeline;

namespace Pero.Engine.Pipeline.Stages;

public sealed class SpellCheckStage : IPipelineStage
{
    private readonly ISpellChecker _spellChecker;

    public SpellCheckStage(ISpellChecker spellChecker)
    {
        ArgumentNullException.ThrowIfNull(spellChecker);
        _spellChecker = spellChecker;
    }

    public string Name => "SpellCheck";

    public void Execute(IPipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        if (!HasAnyEnabledRule(context))
            return;

        _spellChecker.Check(context.Document, context, context.Collector);
    }

    private bool HasAnyEnabledRule(IPipelineContext context)
    {
        foreach (RuleDescriptor rule in _spellChecker.SupportedRules)
        {
            if (context.Profile.IsRuleEnabled(rule))
                return true;
        }

        return false;
    }
}
