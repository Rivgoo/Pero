using Pero.Core.Diagnostics;
using Pero.Core.Text;

namespace Pero.Tests.Core.Diagnostics;

public sealed class SuggestedFixTests
{
    [Fact]
    public void FactoryHelpers_ConstructStructuredFixesWithExpectedKinds()
    {
        var span = new TextSpan(4, 3);

        SuggestedFix replace = SuggestedFix.Replace(span, "світ", 0.9f, "fix.replace");
        replace.Kind.Should().Be(FixKind.Replace);
        replace.Edits.Should().ContainSingle().Which.Should().Be(new TextEdit(span, "світ"));
        replace.Confidence.Should().Be(0.9f);
        replace.DisplayLabelKey.Should().Be("fix.replace");

        SuggestedFix split = SuggestedFix.Split(span, "а б");
        split.Kind.Should().Be(FixKind.Split);

        SuggestedFix merge = SuggestedFix.Merge(span, "аб");
        merge.Kind.Should().Be(FixKind.Merge);

        SuggestedFix insert = SuggestedFix.Insert(5, " ");
        insert.Kind.Should().Be(FixKind.Insert);
        insert.Edits.Should().ContainSingle().Which.Should().Be(new TextEdit(new TextSpan(5, 0), " "));

        SuggestedFix delete = SuggestedFix.Delete(span);
        delete.Kind.Should().Be(FixKind.Delete);
        delete.DisplayLabelKey.Should().Be("fix.delete_symbol");
        delete.Edits.Should().ContainSingle().Which.ReplacementText.Should().BeEmpty();
    }

    [Fact]
    public void Constructors_EnforceEditNonEmptyAndValidConfidence()
    {
        ((Action)(() => _ = new SuggestedFix(FixKind.Replace, []))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => _ = new SuggestedFix((FixKind)99, [new TextEdit(TextSpan.Empty, "x")])))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new SuggestedFix(FixKind.Replace, [new TextEdit(TextSpan.Empty, "x")], -0.1f)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new SuggestedFix(FixKind.Replace, [new TextEdit(TextSpan.Empty, "x")], float.NaN)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new TextEdit(TextSpan.Empty, null!))).Should().ThrowExactly<ArgumentNullException>();
    }
}
