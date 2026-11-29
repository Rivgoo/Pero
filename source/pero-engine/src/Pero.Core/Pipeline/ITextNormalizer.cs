using Pero.Core.Text;

namespace Pero.Core.Pipeline;

public interface ITextNormalizer
{
    NormalizedTextResult Normalize(SourceText sourceText);
}
