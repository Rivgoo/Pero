using Pero.Core.Pipeline;
using Pero.Engine.PreTokenization.Detectors;

namespace Pero.Engine.PreTokenization;

public sealed class PreTokenizationOptions
{
    public PreTokenizationOptions(IEnumerable<ITextFragmentDetector> detectors)
    {
        ArgumentNullException.ThrowIfNull(detectors);
        Detectors = detectors.OrderByDescending(static d => d.Priority).ToArray();
    }

    public IReadOnlyList<ITextFragmentDetector> Detectors { get; }

    public static PreTokenizationOptions CreateDefault()
    {
        var list = new List<ITextFragmentDetector>
        {
            new SafeCodeBlockDetector(),
            new UrlDetector(),
            new EmailDetector(),
            new MarkdownFormatDetector(),
            new FilePathDetector(),
            new FileNameDetector()
        };

        list.AddRange(NetworkIdentifierDetector.CreateDefaultDetectors());
        list.AddRange(NumericEntityDetector.CreateDefaultDetectors());

        return new PreTokenizationOptions(list);
    }
}
