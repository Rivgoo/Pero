using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.PreTokenization;

/// <summary>
/// Partitions normalized text into <see cref="FragmentKind.Prose"/> and <see cref="FragmentKind.ProtectedEntity"/> segments
/// by running detectors in descending priority strictly over unclaimed prose intervals.
/// </summary>
public sealed class DetectorPipelinePreTokenizer : IPreTokenizer
{
    private readonly IReadOnlyList<ITextFragmentDetector> _detectors;

    public DetectorPipelinePreTokenizer(PreTokenizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _detectors = options.Detectors;
    }

    public IReadOnlyList<TextFragment> Scan(string normalizedText, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedText);

        if (normalizedText.Length == 0)
            return [];

        if (_detectors.Count == 0)
            return [new TextFragment(normalizedText, FragmentKind.Prose, new TextSpan(0, normalizedText.Length))];

        var proseIntervals = new List<TextSpan> { new(0, normalizedText.Length) };
        var protectedFragments = new List<TextFragment>();
        var localMatches = new List<TextFragment>();
        var nextProseIntervals = new List<TextSpan>();

        foreach (var detector in _detectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (proseIntervals.Count == 0)
                break;

            nextProseIntervals.Clear();

            foreach (var interval in proseIntervals)
            {
                cancellationToken.ThrowIfCancellationRequested();
                localMatches.Clear();

                ReadOnlySpan<char> slice = normalizedText.AsSpan(interval.Start, interval.Length);
                detector.Detect(slice, localMatches, cancellationToken);

                if (localMatches.Count == 0)
                {
                    nextProseIntervals.Add(interval);
                    continue;
                }

                if (localMatches.Count > 1)
                    localMatches.Sort(static (a, b) => a.Span.Start.CompareTo(b.Span.Start));

                int cursor = 0;
                foreach (var match in localMatches)
                {
                    if (match.Span.Length == 0 || match.Span.Start < cursor || match.Span.End > interval.Length)
                        continue;

                    if (match.Span.Start > cursor)
                        nextProseIntervals.Add(new TextSpan(interval.Start + cursor, match.Span.Start - cursor));

                    var absoluteSpan = new TextSpan(interval.Start + match.Span.Start, match.Span.Length);
                    protectedFragments.Add(new TextFragment(match.Text, FragmentKind.ProtectedEntity, absoluteSpan, match.EntityKind));
                    cursor = match.Span.End;
                }

                if (cursor < interval.Length)
                    nextProseIntervals.Add(new TextSpan(interval.Start + cursor, interval.Length - cursor));
            }

            (proseIntervals, nextProseIntervals) = (nextProseIntervals, proseIntervals);
        }

        if (protectedFragments.Count == 0)
            return [new TextFragment(normalizedText, FragmentKind.Prose, new TextSpan(0, normalizedText.Length))];

        return MergeOrderedFragments(normalizedText, proseIntervals, protectedFragments);
    }

    private static IReadOnlyList<TextFragment> MergeOrderedFragments(
        string text,
        List<TextSpan> proseIntervals,
        List<TextFragment> protectedFragments)
    {
        protectedFragments.Sort(static (a, b) => a.Span.Start.CompareTo(b.Span.Start));

        var result = new List<TextFragment>(proseIntervals.Count + protectedFragments.Count);
        int pIdx = 0;
        int eIdx = 0;

        while (pIdx < proseIntervals.Count || eIdx < protectedFragments.Count)
        {
            bool takeProse = eIdx >= protectedFragments.Count ||
                (pIdx < proseIntervals.Count && proseIntervals[pIdx].Start < protectedFragments[eIdx].Span.Start);

            if (takeProse)
            {
                var span = proseIntervals[pIdx++];
                result.Add(new TextFragment(text.Substring(span.Start, span.Length), FragmentKind.Prose, span));
            }
            else
            {
                result.Add(protectedFragments[eIdx++]);
            }
        }

        return result;
    }
}
