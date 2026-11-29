using Pero.Core.Identity;
using Pero.Core.Morphology;

namespace Pero.Core.Engine;

public sealed record ParadigmFormEntry(string Form, MorphologicalTag Tag);

public sealed record ParadigmReport(
    LanguageCode Language,
    string Lemma,
    IReadOnlyList<ParadigmFormEntry> Forms);
