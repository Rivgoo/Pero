using Pero.Core.Text;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Core.Text;

public sealed class SourceMapTests
{
    [Fact]
    public void Identity_ReturnsExactInputSpanInConstantPath()
    {
        var map = SourceMap.Identity(12);
        map.IsIdentity.Should().BeTrue();
        map.RawLength.Should().Be(12);
        map.NormalizedLength.Should().Be(12);
        map.Anchors.Should().BeEmpty();

        var span = new TextSpan(3, 4);
        map.MapToRaw(span).Should().Be(span);
        map.MapToRaw(TextSpan.Empty).Should().Be(TextSpan.Empty);
    }

    [Fact]
    public void FromAnchors_ValidatesInvariants()
    {
        ((Action)(() => SourceMap.FromAnchors(5, 5, null!))).Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => SourceMap.FromAnchors(5, 4, []))).Should().ThrowExactly<ArgumentException>();

        SourceMap sameLen = SourceMap.FromAnchors(5, 5, []);
        sameLen.IsIdentity.Should().BeTrue();

        ((Action)(() => SourceMap.FromAnchors(5, 4, [new OffsetAnchor(4, 4, 1, 1)])))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();

        ((Action)(() => SourceMap.FromAnchors(10, 8, [new OffsetAnchor(2, 9, 1, 2)])))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();

        OffsetAnchor[] overlappingNorm =
        [
            new OffsetAnchor(1, 1, 2, 2),
            new OffsetAnchor(2, 4, 1, 1)
        ];
        ((Action)(() => SourceMap.FromAnchors(10, 10, overlappingNorm)))
            .Should().ThrowExactly<ArgumentException>();

        OffsetAnchor[] overlappingRaw =
        [
            new OffsetAnchor(1, 1, 1, 3),
            new OffsetAnchor(3, 3, 1, 1)
        ];
        ((Action)(() => SourceMap.FromAnchors(10, 10, overlappingRaw)))
            .Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void MapToRaw_WithLeadingBomAndTrailingZwsp_ShiftsAndDoesNotAbsorbTrailingDeletedChars()
    {
        // Raw: "\uFEFFabc\u200B" (length 5) -> Normalized: "abc" (length 3)
        var map = SourceMap.FromAnchors(
            rawLength: 5,
            normalizedLength: 3,
            [
                new OffsetAnchor(0, 0, 0, 1),
                new OffsetAnchor(3, 4, 0, 1)
            ]);

        map.IsIdentity.Should().BeFalse();
        map.MapToRaw(new TextSpan(0, 3)).Should().Be(TextSpan.FromBounds(1, 4));
        map.MapToRaw(new TextSpan(0, 0)).Should().Be(new TextSpan(1, 0));
        map.MapToRaw(new TextSpan(3, 0)).Should().Be(new TextSpan(5, 0));
    }

    [Fact]
    public void MapToRaw_WithInteriorSoftHyphen_AbsorbsIntoEnclosingTokenOnly()
    {
        // Raw: "пр\u00ADивт" (length 6) -> Normalized: "привт" (length 5)
        var map = SourceMap.FromAnchors(
            rawLength: 6,
            normalizedLength: 5,
            [new OffsetAnchor(2, 2, 0, 1)]);

        map.MapToRaw(new TextSpan(0, 5)).Should().Be(TextSpan.FromBounds(0, 6));
        map.MapToRaw(new TextSpan(0, 2)).Should().Be(TextSpan.FromBounds(0, 2));
        map.MapToRaw(new TextSpan(2, 3)).Should().Be(TextSpan.FromBounds(3, 6));
        map.MapToRaw(new TextSpan(2, 0)).Should().Be(new TextSpan(3, 0));
    }

    [Fact]
    public void MapToRaw_WithNfcContractionAndExpansion_SnapsOutwardToClusterBoundaries()
    {
        // Contraction: "aИ\u0306b" (len 4) -> "aЙb" (len 3) at [1..2) <- [1..3)
        // Expansion:   "X" (len 1) -> "YZ" (len 2) at [3..5) <- [4..5)
        var map = SourceMap.FromAnchors(
            rawLength: 5,
            normalizedLength: 5,
            [
                new OffsetAnchor(1, 1, 1, 2),
                new OffsetAnchor(3, 4, 2, 1)
            ]);

        map.MapToRaw(new TextSpan(1, 1)).Should().Be(TextSpan.FromBounds(1, 3));
        map.MapToRaw(new TextSpan(3, 1)).Should().Be(TextSpan.FromBounds(4, 5));
        map.MapToRaw(new TextSpan(4, 1)).Should().Be(TextSpan.FromBounds(4, 5));
        map.MapToRaw(new TextSpan(4, 0)).Should().Be(new TextSpan(4, 0));
        map.MapToRaw(new TextSpan(5, 0)).Should().Be(new TextSpan(5, 0));
    }

    [Fact]
    public void MapToRaw_ThrowsWhenNormalizedSpanExceedsNormalizedLength()
    {
        var map = SourceMap.Identity(4);
        Action act = () => map.MapToRaw(new TextSpan(2, 3));
        act.Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void MapToRaw_RandomizedMonotoneAnchors_AlwaysSatisfyMonotonicityAndBounds()
    {
        var rng = new Random(2026);

        for (int seed = 0; seed < 500; seed++)
        {
            var anchors = new List<OffsetAnchor>();
            int normCursor = 0;
            int rawCursor = 0;
            int segments = rng.Next(1, 8);

            for (int s = 0; s < segments; s++)
            {
                int identicalGap = rng.Next(0, 5);
                normCursor += identicalGap;
                rawCursor += identicalGap;

                int opKind = rng.Next(0, 3);
                int normLen = opKind == 0 ? 0 : rng.Next(1, 4);
                int rawLen = opKind == 0 ? rng.Next(1, 3) : rng.Next(1, 4);

                anchors.Add(new OffsetAnchor(normCursor, rawCursor, normLen, rawLen));
                normCursor += normLen;
                rawCursor += rawLen;
            }

            int tail = rng.Next(0, 4);
            normCursor += tail;
            rawCursor += tail;

            var rawText = new SourceText(new string('r', rawCursor));
            string normText = new string('n', normCursor);
            var map = SourceMap.FromAnchors(rawCursor, normCursor, anchors);

            SourceMapVerifier.VerifyInvariants(rawText, normText, map);
        }
    }
}
