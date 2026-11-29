using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Tests.Core.Document;

public sealed class AnnotationStoreTests
{
    private sealed class TestSpanLayer(string layerId, int marker) : IAnnotationLayer
    {
        public string LayerId => layerId;
        public int Marker => marker;
    }

    private sealed class SecondaryLayer(IReadOnlyList<TextSpan> spans) : IArtifactClaimLayer
    {
        public string LayerId => "test.claims";
        public IReadOnlyList<TextSpan> ClaimedSpans => spans;
        public bool IsClaimed(TextSpan span) => ClaimedSpans.Any(c => c.OverlapsWith(span));
    }

    [Fact]
    public void SetTryGetAndGetRequired_ManageTypedLayersSafely()
    {
        var store = new AnnotationStore();

        store.TryGetLayer<TestSpanLayer>(out TestSpanLayer? missing).Should().BeFalse();
        missing.Should().BeNull();

        ((Action)(() => store.GetRequiredLayer<TestSpanLayer>())).Should().ThrowExactly<InvalidOperationException>();

        var first = new TestSpanLayer("layer-1", 1);
        store.SetLayer(first);
        store.GetRequiredLayer<TestSpanLayer>().Should().BeSameAs(first);

        var replacement = new TestSpanLayer("layer-1", 2);
        store.SetLayer(replacement);
        store.GetRequiredLayer<TestSpanLayer>().Marker.Should().Be(2);

        store.SetLayer<IArtifactClaimLayer>(new SecondaryLayer([new TextSpan(0, 4)]));
        store.GetRequiredLayer<IArtifactClaimLayer>().IsClaimed(new TextSpan(2, 3)).Should().BeTrue();
    }

    [Fact]
    public void AnnotationStore_SupportsConcurrentReadsAndWrites()
    {
        var store = new AnnotationStore();
        store.SetLayer(new TestSpanLayer("seed", 0));

        Parallel.For(0, 200, i =>
        {
            store.SetLayer(new TestSpanLayer("seed", i));
            store.TryGetLayer<TestSpanLayer>(out TestSpanLayer? layer).Should().BeTrue();
            layer.Should().NotBeNull();
        });
    }
}
