namespace Pero.Core.Languages;

[Flags]
public enum LanguageCapabilities
{
    None = 0,
    SpellCheck = 1 << 0,
    GrammarAndStyle = 1 << 1,
    Morphology = 1 << 2,
    ParadigmGeneration = 1 << 3,
    NgramContextRanking = 1 << 4,
    UserLexicon = 1 << 5
}
