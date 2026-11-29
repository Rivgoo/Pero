using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Engine.Pipeline;

/// <summary>
/// Immutable annotation layer storing spans resolved during pre-spelling artifact/boundary analysis.
/// </summary>
internal sealed class ArtifactClaimLayer : IArtifactClaimLayer
{
    public ArtifactClaimLayer(IReadOnlyList<TextSpan> claimedSpans)
    {
        ArgumentNullException.ThrowIfNull(claimedSpans);
        ClaimedSpans = claimedSpans;
    }

    public string LayerId => "pero.artifact-claims";

    public IReadOnlyList<TextSpan> ClaimedSpans { get; }

    public bool IsClaimed(TextSpan span)
    {
        for (int i = 0; i < ClaimedSpans.Count; i++)
        {
            TextSpan claimed = ClaimedSpans[i];
            if (claimed.OverlapsWith(span))
                return true;

            if (span.IsEmpty && claimed.Start <= span.Start && span.Start < claimed.End)
                return true;
        }

        return false;
    }
}
