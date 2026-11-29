using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Core.Engine;

public sealed record InspectionReport(
    AnalysisReport Analysis,
    string NormalizedText,
    bool SourceMapIsIdentity,
    IReadOnlyList<OffsetAnchor> SourceMapAnchors,
    IReadOnlyList<TextFragment> Fragments,
    IReadOnlyList<Paragraph> Paragraphs,
    IReadOnlyList<InspectedTokenMorphology> TokenMorphology,
    IReadOnlyList<SuppressedDiagnostic> SuppressedDiagnostics,
    IReadOnlyList<SpellCheckTrace> SpellCheckTraces);
