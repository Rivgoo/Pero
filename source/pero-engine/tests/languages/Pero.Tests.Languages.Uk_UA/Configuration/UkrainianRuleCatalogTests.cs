using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Languages.Uk_UA;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Configuration;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianRuleCatalogTests(UkrainianEngineFixture fixture)
{
    [Fact]
    public void AllRules_Contain83UniqueDescriptors_AndMatchInitializedEngineMetadata()
    {
        UkrainianRuleCatalog.AllRules.Should().HaveCount(83);
        UkrainianRuleCatalog.AllRules.Select(static r => r.Id).Should().OnlyHaveUniqueItems();
        UkrainianRuleCatalog.AllRules.Should().AllSatisfy(static r =>
        {
            r.Id.Value.Should().StartWith("UK_UA_");
            r.ArbitrationPriority.Should().BeInRange(1, 99);
        });

        fixture.Metadata.Rules.Should().BeEquivalentTo(UkrainianRuleCatalog.AllRules);

        foreach (RuleDescriptor descriptor in UkrainianRuleCatalog.AllRules)
            UkrainianRuleCatalog.Get(descriptor.Id).Should().Be(descriptor);
    }

    [Fact]
    public void ArbitrationPriorityTiers_MaintainStrictDomainPrecedenceOrder()
    {
        int mojibake = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactMojibakeId).ArbitrationPriority;
        int wrongLayout = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactWrongLayoutId).ArbitrationPriority;
        int ruLayout = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactRussianLayoutId).ArbitrationPriority;
        int homoglyph = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactHomoglyphId).ArbitrationPriority;
        int camelCase = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingCamelCaseId).ArbitrationPriority;
        int gluedWords = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingGluedWordsId).ArbitrationPriority;
        int shiftedSpace = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpacingShiftedBoundaryId).ArbitrationPriority;
        int phraseDup = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.DuplicationPhraseId).ArbitrationPriority;
        int prepCase = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarPrepositionCaseId).ArbitrationPriority;
        int adjNoun = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarAdjNounAgreementId).ArbitrationPriority;
        int numAgree = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarNumeralAgreementId).ArbitrationPriority;
        int subjVerb = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarSubjectVerbAgreementId).ArbitrationPriority;
        int realWord = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingRealWordId).ArbitrationPriority;
        int modalInf = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarInfinitiveGovernmentId).ArbitrationPriority;
        int spellingError = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingErrorId).ArbitrationPriority;
        int unknownWord = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingUnknownWordId).ArbitrationPriority;
        int spaceBefore = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctSpaceBeforeId).ArbitrationPriority;
        int mixedCase = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.CaseMixedId).ArbitrationPriority;
        int excessiveExcl = UkrainianRuleCatalog.Get(UkrainianRuleCatalog.PunctExcessiveExclamationId).ArbitrationPriority;

        mojibake.Should().BeGreaterThan(wrongLayout);
        wrongLayout.Should().BeGreaterThan(ruLayout);
        ruLayout.Should().BeGreaterThan(homoglyph);
        homoglyph.Should().BeGreaterThan(camelCase);
        camelCase.Should().BeGreaterThan(gluedWords);
        gluedWords.Should().BeGreaterThan(shiftedSpace);
        shiftedSpace.Should().BeGreaterThan(phraseDup);
        phraseDup.Should().BeGreaterThan(prepCase);
        prepCase.Should().BeGreaterThan(adjNoun);
        adjNoun.Should().BeGreaterThan(numAgree);
        numAgree.Should().BeGreaterThan(subjVerb);
        subjVerb.Should().BeGreaterThan(realWord);
        realWord.Should().BeGreaterThan(modalInf);
        modalInf.Should().BeGreaterThan(spellingError);
        spellingError.Should().BeGreaterThan(unknownWord);
        unknownWord.Should().BeGreaterThan(spaceBefore);
        spaceBefore.Should().BeGreaterThan(mixedCase);
        mixedCase.Should().BeGreaterThan(excessiveExcl);

        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingErrorId).DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingUnknownWordId).DefaultSeverity.Should().Be(DiagnosticSeverity.Warning);
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.SpellingRealWordId).DefaultSeverity.Should().Be(DiagnosticSeverity.Warning);
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarPrepositionCaseId).Category.Should().Be(DiagnosticCategory.Grammar);
    }

    [Fact]
    public void RulesById_ContainsAllDeclaredIds()
    {
        IReadOnlyDictionary<RuleId, RuleDescriptor> byId = UkrainianRuleCatalog.RulesById;
        byId.Should().HaveCount(83);
        byId.ContainsKey(UkrainianRuleCatalog.NumWrongDashRangeId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.StructuralUnmatchedCloseId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.ArtifactMojibakeId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.ArtifactHtmlEntityId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.ArtifactRussianLayoutId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.ArtifactTransliterationId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.SpacingShiftedBoundaryId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.SpacingStutterFragmentId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.SpellingRealWordId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.PunctMalformedEllipsisId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.PunctReversedOrMixedQuotesId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.GrammarPrepositionCaseId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.GrammarAdjNounAgreementId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.GrammarNumeralAgreementId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.GrammarSubjectVerbAgreementId).Should().BeTrue();
        byId.ContainsKey(UkrainianRuleCatalog.GrammarInfinitiveGovernmentId).Should().BeTrue();
    }
}
