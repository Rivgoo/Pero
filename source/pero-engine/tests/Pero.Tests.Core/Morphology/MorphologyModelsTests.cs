using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Core.Morphology;

public sealed class MorphologyModelsTests
{
    [Fact]
    public void MorphologicalEntry_WordForm_AndLexiconMetadata_EnforceContracts()
    {
        var tag = new SyntheticMorphologyTag("noun", "v_naz:s");
        var entry = new MorphologicalEntry("книга", tag);
        var wordForm = new WordForm<SyntheticMorphologyTag>("книги", tag);
        var meta = new LexiconMetadata(LanguageCode.UkUa, 100, 25, 2);

        entry.Lemma.Should().Be("книга");
        entry.Tag.Should().BeSameAs(tag);
        wordForm.Form.Should().Be("книги");
        wordForm.Tag.Should().BeSameAs(tag);
        meta.EntryCount.Should().Be(100u);
        meta.LemmaCount.Should().Be(25u);
        meta.FormatVersion.Should().Be(2);

        ((Action)(() => _ = new MorphologicalEntry("", tag))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => _ = new MorphologicalEntry("книга", null!))).Should().ThrowExactly<ArgumentNullException>();
    }
}
