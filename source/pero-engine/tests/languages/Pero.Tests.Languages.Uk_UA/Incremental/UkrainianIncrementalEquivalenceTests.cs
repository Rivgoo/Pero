using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Engine;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Incremental;
using Pero.Engine.PreTokenization.Detectors;
using Pero.Engine.Spelling.Fuzzy;
using Pero.Engine.Spelling.Penalty;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Incremental;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianIncrementalEquivalenceTests(UkrainianEngineFixture fixture)
{
    [Fact]
    public void AnalyzeIncremental_MultiParagraphEditsDirtySourceMapListsAndCodeBlocks_MatchesFullAnalyzeBitForBit()
    {
        const string sessionKey = "uk-multi-para-equiv";
        string text =
            "\uFEFFПр\u00ADивт\u00A0,  світ\u200B!\n\n" +
            "Він сказав: «Перше речення. Друге речення.»\n\n" +
            "План:\n" +
            "- Перший пункт з кнга.\n" +
            "- Другий пункт і 10-20.\n\n" +
            "<div>\n<p>код</p>\n\n<p>блок</p>\n</div>\n\n" +
            "Фінальний абзац про и\u0306огурт і прaво.";

        IncrementalAnalysisReport initial = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey,
            baseVersion: 0,
            targetVersion: 1,
            mode: IncrementalSyncMode.Full,
            language: LanguageCode.UkUa,
            fullText: text,
            timeBudgetMs: 10_000.0)).AssertSuccess();

        initial.IsComplete.Should().BeTrue();
        AssertEquivalentToFullAnalyze(text, initial);

        long version = 1;

        // Edit 1: Fix typo in list item
        int listTypoIdx = text.IndexOf("кнга", StringComparison.Ordinal);
        text = ApplyDeltaAndAssertEquivalent(
            fixture.Engine, sessionKey, ref version, text, listTypoIdx, 4, "книгою", "fix typo in list item");

        // Edit 2: Remove "- " before "Другий" so two chunks merge structurally
        int secondBulletIdx = text.IndexOf("- Другий", StringComparison.Ordinal);
        text = ApplyDeltaAndAssertEquivalent(
            fixture.Engine, sessionKey, ref version, text, secondBulletIdx, 2, string.Empty, "collapse list marker");

        // Edit 3: Insert a blank line splitting the first sentence
        int splitIdx = text.IndexOf("«Перше", StringComparison.Ordinal) + "«Перше речення.".Length;
        text = ApplyDeltaAndAssertEquivalent(
            fixture.Engine, sessionKey, ref version, text, splitIdx, 0, "\n\n", "insert blank line splitting quoted paragraph");

        // Edit 4: Edit inside multi-line HTML block
        int htmlInnerIdx = text.IndexOf("блок", StringComparison.Ordinal);
        text = ApplyDeltaAndAssertEquivalent(
            fixture.Engine, sessionKey, ref version, text, htmlInnerIdx, 4, "текст", "edit inside multiline code block");

        // Edit 5: Introduce typo in final paragraph
        int finalIdx = text.IndexOf("прaво", StringComparison.Ordinal);
        _ = ApplyDeltaAndAssertEquivalent(
            fixture.Engine, sessionKey, ref version, text, finalIdx, 5, "право і кнга", "edit final paragraph");
    }

    [Fact]
    public void AnalyzeIncremental_MegaParagraphTier2ProgressiveAndWarmEdits_MatchFullAnalyzeExactly()
    {
        const string sessionKey = "uk-mega-para-equiv";
        var sb = new StringBuilder();

        for (int i = 0; i < 40; i++)
        {
            if (i > 0)
                sb.Append(' ');

            if (i == 3)
                sb.Append("Це була кнга про сучасну науку.");
            else if (i == 19)
                sb.Append("У цьому місті првит звучить щиро.");
            else if (i == 37)
                sb.Append("Він зупинився і тихо промовив...");
            else if (i == 38)
                sb.Append("наступне слово було з малої літери.");
            else
                sb.Append("Сучасна українська мова розвивається дуже швидко щодня.");
        }

        string megaText = sb.ToString();
        megaText.Length.Should().BeGreaterThan(2_000);

        // Cold progressive run with tiny time budget to exercise multi-step mega-paragraph continuation
        IncrementalAnalysisReport report = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey,
            baseVersion: 0,
            targetVersion: 1,
            mode: IncrementalSyncMode.Full,
            language: LanguageCode.UkUa,
            fullText: megaText,
            viewport: new ViewportHint(megaText.Length / 2, (megaText.Length / 2) - 200, (megaText.Length / 2) + 200),
            timeBudgetMs: 1.5)).AssertSuccess();

        int iterations = 0;
        while (!report.IsComplete && iterations++ < 60)
        {
            report = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
                sessionKey,
                baseVersion: 1,
                targetVersion: 1,
                mode: IncrementalSyncMode.Continue,
                language: LanguageCode.UkUa,
                viewport: new ViewportHint(megaText.Length / 2, (megaText.Length / 2) - 200, (megaText.Length / 2) + 200),
                timeBudgetMs: 2.0)).AssertSuccess();
        }

        report.IsComplete.Should().BeTrue();
        AssertEquivalentToFullAnalyze(megaText, report);

        // Warm Edit 1: Fix "првит" inside sentence #19 (Tier 2 dirty window only)
        long version = 1;
        int typoIdx = megaText.IndexOf("првит", StringComparison.Ordinal);
        megaText = ApplyDeltaAndAssertEquivalent(fixture.Engine, sessionKey, ref version, megaText, typoIdx, 5, "привіт", "fix middle mega-paragraph sentence");

        // Warm Edit 2: Change "..." at end of sentence #37 to "." -> must trigger UK_UA_CASE_SENTENCE_START in sentence #38!
        int ellipsisIdx = megaText.IndexOf("промовив...", StringComparison.Ordinal) + "промовив".Length;
        megaText = ApplyDeltaAndAssertEquivalent(fixture.Engine, sessionKey, ref version, megaText, ellipsisIdx, 3, ".", "toggle continuation cue before lowercase sentence");

        // Warm Edit 3: Toggle AnalysisProfile inside mega-paragraph -> must update ContentKeyHash cleanly without cache poisoning!
        var noCaseProfile = new AnalysisProfile(disabledRules: new HashSet<RuleId> { UkrainianRuleCatalog.CaseSentenceStartId });
        IncrementalAnalysisReport profileToggled = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey,
            baseVersion: version,
            targetVersion: version + 1,
            mode: IncrementalSyncMode.Recheck,
            language: LanguageCode.UkUa,
            profile: noCaseProfile,
            timeBudgetMs: 10_000.0)).AssertSuccess();
        version++;

        AnalysisReport baselineNoCase = fixture.Engine.Analyze(new AnalysisCommand(megaText, LanguageCode.UkUa, noCaseProfile)).AssertSuccess();
        AssertDiagnosticsEquivalent(megaText, profileToggled.Diagnostics, baselineNoCase.Diagnostics, "profile toggle in mega-paragraph");

        // Warm Edit 4: Insert blank line splitting mega-paragraph in two
        int splitOffset = megaText.IndexOf("У цьому місті", StringComparison.Ordinal);
        _ = ApplyDeltaAndAssertEquivalent(fixture.Engine, sessionKey, ref version, megaText, splitOffset, 0, "\n\n", "split mega-paragraph");
    }

    [Fact]
    public async Task AnalyzeIncremental_TargetedUserLexiconInvalidationAndBoundaryParity_MatchFullAnalyze()
    {
        using var isolatedEngine = new PeroEngine();
        isolatedEngine.RegisterLanguagePack(new UkrainianLanguagePack()).AssertSuccess();
        (await isolatedEngine.InitializeLanguageAsync(
            LanguageCode.UkUa,
            UkrainianLanguagePack.CreateEmbeddedResourceProvider())).AssertSuccess();

        var userLexicon = new InMemoryUserLexicon();
        isolatedEngine.ConfigureUserLexicon(LanguageCode.UkUa, userLexicon).AssertSuccess();

        const string sessionKey = "lex-targeted-session";
        const string text =
            "Перший абзац абсолютно чистий.\n\n" +
            "Другий абзац про Квантофібрилятор.\n\n" +
            "Третій абзац теж чистий.";

        IncrementalAnalysisReport r1 = isolatedEngine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey, 0, 1, IncrementalSyncMode.Full, LanguageCode.UkUa, fullText: text, timeBudgetMs: 10_000.0)).AssertSuccess();
        r1.Diagnostics.Should().Contain(d => d.OriginalText == "Квантофібрилятор");

        // Adding word present ONLY in chunk 1 must reprocess strictly 1 chunk!
        userLexicon.Add("Квантофібрилятор");
        IncrementalAnalysisReport r2 = isolatedEngine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey, 1, 2, IncrementalSyncMode.Recheck, LanguageCode.UkUa, timeBudgetMs: 10_000.0)).AssertSuccess();

        r2.ProcessedChunksCount.Should().Be(1, "only the paragraph containing Квантофібрилятор should be invalidated");
        r2.Diagnostics.Should().BeEmpty();

        // Removing the word must reprocess strictly 1 chunk again!
        userLexicon.Remove("Квантофібрилятор");
        IncrementalAnalysisReport r3 = isolatedEngine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey, 2, 3, IncrementalSyncMode.Recheck, LanguageCode.UkUa, timeBudgetMs: 10_000.0)).AssertSuccess();

        r3.ProcessedChunksCount.Should().Be(1);
        AnalysisReport baseline = isolatedEngine.Analyze(new AnalysisCommand(text, LanguageCode.UkUa)).AssertSuccess();
        AssertDiagnosticsEquivalent(text, r3.Diagnostics, baseline.Diagnostics, "after user lexicon removal");
    }

    [Fact]
    public void AnalyzeIncremental_BoundaryParityAndBomStructuralOffsets_MatchFullAnalyzeExactly()
    {
        string[] edgeTexts =
        [
            "(\n\nПривіт.)",
            "Що?!..\nНовий абзац.",
            "\uFEFF(Це перший дуже довгий абзац з пробілами і словами " + string.Concat(Enumerable.Repeat("Українська мова розвивається щодня. ", 30)),
            string.Concat(Enumerable.Repeat("Сучасний текст без особливостей триває. ", 15)) +
            "<div>\n" +
            string.Concat(Enumerable.Repeat("Код всередині блоку і слова тривають. ", 15)) +
            "</div>"
        ];

        for (int i = 0; i < edgeTexts.Length; i++)
        {
            string doc = edgeTexts[i];
            string key = $"edge-{i}";
            IncrementalAnalysisReport inc = fixture.Engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
                key, 0, 1, IncrementalSyncMode.Full, LanguageCode.UkUa, fullText: doc, timeBudgetMs: 10_000.0)).AssertSuccess();

            AssertEquivalentToFullAnalyze(doc, inc, $"edge case #{i}");
        }

        // Edit prose inside <div>...</div> mega-paragraph and assert exact parity
        string htmlMega = edgeTexts[3];
        int editPos = htmlMega.IndexOf("блоку", StringComparison.Ordinal);
        long ver = 1;
        _ = ApplyDeltaAndAssertEquivalent(
            fixture.Engine, "edge-3", ref ver, htmlMega, editPos, 5, "контейнера", "edit inside protected html mega-paragraph");
    }

    [Fact]
    public void Phase1_ThreadSafeFuzzyMatcherAndSafeCodeBlockDetector_EnforceStrictBoundsAndSignals()
    {
        using MemoryStream fstStream = new SyntheticFstStreamBuilder(LanguageCode.UkUa)
            .AddEntry("книга", "noun", "", 31)
            .AddEntry("дорога", "noun", "", 31)
            .BuildCompressedStream();

        var lexicon = Pero.Engine.Data.Fst.FstMorphologicalLexicon.Load(
            fstStream,
            new SyntheticMorphologyDecoder(),
            LanguageCode.UkUa).AssertSuccess();

        SafePenaltyMatrix penalty = SafePenaltyMatrix.Create(new PenaltyMatrixDefinition
        {
            Alphabet = ['а', 'г', 'д', 'и', 'к', 'н', 'о', 'р'],
            Vowels = new HashSet<char> { 'а', 'и', 'о' }
        }).AssertSuccess();

        var strictMatcher = new ThreadSafeFuzzyMatcher<SyntheticMorphologyTag>(
            lexicon,
            penalty,
            new FuzzySearchOptions(maxResults: 5, maxInitialDistance: 1.0f));

        strictMatcher.Suggest("книг").Select(static c => c.Word).Should().Contain("книга");
        strictMatcher.Suggest("абрак").Should().BeEmpty("distance bound must never exceed MaxInitialDistance");

        var codeDetector = new SafeCodeBlockDetector();
        var fragments = new List<TextFragment>();
        const string pureProse = "Привіт, це звичайне українське речення. План: купити книгу; прочитати (увечері).";
        codeDetector.Detect(pureProse.AsSpan(), fragments);
        fragments.Should().BeEmpty();
    }

    private static string ApplyDeltaAndAssertEquivalent(
        PeroEngine engine,
        string sessionKey,
        ref long version,
        string previousText,
        int editStart,
        int deleteLength,
        string insertedText,
        string stepLabel)
    {
        string nextText = string.Concat(
            previousText.AsSpan(0, editStart),
            insertedText,
            previousText.AsSpan(editStart + deleteLength));

        long baseVer = version;
        long targetVer = version + 1;

        IncrementalAnalysisReport deltaReport = engine.AnalyzeIncremental(new IncrementalAnalysisCommand(
            sessionKey,
            baseVersion: baseVer,
            targetVersion: targetVer,
            mode: IncrementalSyncMode.Delta,
            language: LanguageCode.UkUa,
            edit: new IncrementalEdit(editStart, deleteLength, insertedText),
            expectedRawLength: nextText.Length,
            expectedFnv1a32: Fnv1aHash.Compute32(nextText.AsSpan()),
            timeBudgetMs: 10_000.0)).AssertSuccess();

        deltaReport.ResyncRequired.Should().BeFalse($"step '{stepLabel}' must apply without resync");
        deltaReport.IsComplete.Should().BeTrue();
        version = targetVer;

        AnalysisReport full = engine.Analyze(new AnalysisCommand(nextText, LanguageCode.UkUa)).AssertSuccess();
        AssertDiagnosticsEquivalent(nextText, deltaReport.Diagnostics, full.Diagnostics, stepLabel);
        return nextText;
    }

    private void AssertEquivalentToFullAnalyze(string rawText, IncrementalAnalysisReport incremental, string? label = null)
    {
        AnalysisReport full = fixture.Engine.Analyze(new AnalysisCommand(rawText, LanguageCode.UkUa)).AssertSuccess();
        AssertDiagnosticsEquivalent(rawText, incremental.Diagnostics, full.Diagnostics, label);
    }

    private static void AssertDiagnosticsEquivalent(
        string rawText,
        IReadOnlyList<Diagnostic> actual,
        IReadOnlyList<Diagnostic> expected,
        string? label = null)
    {
        DiagnosticVerifier.VerifyUniversalInvariants(rawText, actual);
        DiagnosticVerifier.VerifyUniversalInvariants(rawText, expected);

        string context = label ?? "Equivalence";
        string actualSummary = string.Join(", ", actual.Select(static d => $"[{d.RuleId}] {d.Span} '{d.OriginalText}'"));
        string expectedSummary = string.Join(", ", expected.Select(static d => $"[{d.RuleId}] {d.Span} '{d.OriginalText}'"));

        actual.Should().HaveSameCount(
            expected,
            $"{context}: count mismatch.\nActual:   {actualSummary}\nExpected: {expectedSummary}");

        for (int i = 0; i < expected.Count; i++)
        {
            actual[i].RuleId.Should().Be(expected[i].RuleId, $"{context} index {i}");
            actual[i].Category.Should().Be(expected[i].Category, $"{context} index {i}");
            actual[i].Severity.Should().Be(expected[i].Severity, $"{context} index {i}");
            actual[i].Span.Should().Be(expected[i].Span, $"{context} index {i}");
            actual[i].OriginalText.Should().Be(expected[i].OriginalText, $"{context} index {i}");
            actual[i].Fixes.Should().HaveSameCount(expected[i].Fixes, $"{context} index {i}");

            for (int f = 0; f < expected[i].Fixes.Count; f++)
            {
                actual[i].Fixes[f].Kind.Should().Be(expected[i].Fixes[f].Kind);
                actual[i].Fixes[f].Edits.Should().Equal(expected[i].Fixes[f].Edits);
            }
        }
    }
}
