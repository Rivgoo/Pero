using Pero.Core.Text;

namespace Pero.Core.Pipeline;

public readonly record struct NormalizedTextResult(string NormalizedText, SourceMap SourceMap);
