using System.Globalization;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Morphology;
using Pero.Core.Observability;
using Pero.Core.Text;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Host.Json.Contracts;

/// <summary>
/// Pure Anti-Corruption Layer translating domain objects and <see cref="Result"/> outcomes
/// into trim-safe JSON transport DTOs.
/// </summary>
internal static class HostMapper
{
    public static Result<AnalysisProfile> BuildAnalysisProfile(
        IReadOnlyList<string>? disabledRules,
        IReadOnlyList<string>? disabledCategories,
        IReadOnlyDictionary<string, string>? severityOverrides,
        IReadOnlyList<string>? sessionIgnoredWords,
        IReadOnlyDictionary<string, string>? languageOptions,
        int? maxSuggestions)
    {
        HashSet<RuleId>? disabledRuleSet = null;
        if (disabledRules is { Count: > 0 })
        {
            disabledRuleSet = new HashSet<RuleId>(disabledRules.Count);
            foreach (string rawId in disabledRules)
            {
                if (!string.IsNullOrWhiteSpace(rawId))
                    disabledRuleSet.Add(new RuleId(rawId.Trim()));
            }
        }

        HashSet<DiagnosticCategory>? disabledCategorySet = null;
        if (disabledCategories is { Count: > 0 })
        {
            disabledCategorySet = new HashSet<DiagnosticCategory>(disabledCategories.Count);
            foreach (string rawCat in disabledCategories)
            {
                if (!Enum.TryParse(rawCat, ignoreCase: true, out DiagnosticCategory parsedCategory) ||
                    !Enum.IsDefined(parsedCategory) ||
                    parsedCategory == DiagnosticCategory.None)
                {
                    return Error.Validation(
                        "Profile.InvalidCategory",
                        "Unknown diagnostic category '{0}'.",
                        rawCat);
                }

                disabledCategorySet.Add(parsedCategory);
            }
        }

        Dictionary<RuleId, DiagnosticSeverity>? severityMap = null;
        if (severityOverrides is { Count: > 0 })
        {
            severityMap = new Dictionary<RuleId, DiagnosticSeverity>(severityOverrides.Count);
            foreach ((string rawRuleId, string rawSeverity) in severityOverrides)
            {
                if (string.IsNullOrWhiteSpace(rawRuleId))
                    continue;

                if (!Enum.TryParse(rawSeverity, ignoreCase: true, out DiagnosticSeverity parsedSeverity) ||
                    !Enum.IsDefined(parsedSeverity))
                {
                    return Error.Validation(
                        "Profile.InvalidSeverity",
                        "Unknown diagnostic severity '{0}' for rule '{1}'.",
                        rawSeverity,
                        rawRuleId);
                }

                severityMap[new RuleId(rawRuleId.Trim())] = parsedSeverity;
            }
        }

        HashSet<string>? ignoredSet = null;
        if (sessionIgnoredWords is { Count: > 0 })
        {
            ignoredSet = new HashSet<string>(sessionIgnoredWords.Count, StringComparer.OrdinalIgnoreCase);
            foreach (string word in sessionIgnoredWords)
            {
                if (!string.IsNullOrWhiteSpace(word))
                    ignoredSet.Add(word.Trim());
            }
        }

        int resolvedMaxSuggestions = maxSuggestions ?? 5;
        if (resolvedMaxSuggestions is < 1 or > 20)
        {
            return Error.Validation(
                "Profile.InvalidMaxSuggestions",
                "MaxSuggestionsPerDiagnostic must be between 1 and 20 (received {0}).",
                resolvedMaxSuggestions);
        }

        return Result<AnalysisProfile>.Ok(new AnalysisProfile(
            disabledRuleSet,
            enabledRules: null,
            disabledCategorySet,
            severityMap,
            ignoredSet,
            languageOptions,
            resolvedMaxSuggestions));
    }

    public static Result<IncrementalSyncMode> ParseIncrementalSyncMode(string? rawMode)
    {
        if (string.IsNullOrWhiteSpace(rawMode) ||
            !Enum.TryParse(rawMode.Trim(), ignoreCase: true, out IncrementalSyncMode parsed) ||
            !Enum.IsDefined(parsed) ||
            int.TryParse(rawMode.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return Error.Validation(
                "Incremental.InvalidSyncMode",
                "Unknown incremental sync mode '{0}'.",
                rawMode ?? "<null>");
        }

        return Result<IncrementalSyncMode>.Ok(parsed);
    }

    public static HostErrorDto MapError(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        Dictionary<string, string>? stringParameters = null;
        if (error.Parameters is { Count: > 0 })
        {
            stringParameters = new Dictionary<string, string>(error.Parameters.Count, StringComparer.Ordinal);
            foreach ((string key, object value) in error.Parameters)
                stringParameters[key] = FormatErrorParameter(value);
        }

        return new HostErrorDto(error.Code, error.Description, error.ErrorType.ToString(), stringParameters);
    }

    public static HostLanguageMetadataDto MapLanguageMetadata(LanguageMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        List<string> capabilities = MapCapabilities(metadata.Capabilities);
        var rules = new HostRuleDescriptorDto[metadata.Rules.Count];

        for (int i = 0; i < metadata.Rules.Count; i++)
            rules[i] = MapRuleDescriptor(metadata.Rules[i]);

        return new HostLanguageMetadataDto(
            metadata.Code.Value,
            metadata.NativeName,
            capabilities,
            metadata.Lexicon.EntryCount,
            metadata.Lexicon.LemmaCount,
            metadata.Lexicon.FormatVersion,
            metadata.BigramCount,
            metadata.TrigramCount,
            rules);
    }

    public static HostWarningDto[] MapWarnings(IReadOnlyList<EngineWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);

        if (warnings.Count == 0)
            return [];

        var result = new HostWarningDto[warnings.Count];
        for (int i = 0; i < warnings.Count; i++)
        {
            EngineWarning w = warnings[i];
            result[i] = new HostWarningDto(w.Code, w.Message, w.Component);
        }

        return result;
    }

    public static HostAnalyzeResponseDto MapAnalysisReport(
        string requestId,
        AnalysisReport report,
        double processingTimeMs)
    {
        ArgumentNullException.ThrowIfNull(report);

        return new HostAnalyzeResponseDto(
            requestId,
            IsSuccess: true,
            MapDiagnostics(report.Diagnostics),
            MapStatistics(report.Statistics),
            MapWarnings(report.Warnings),
            MapTelemetry(report.Telemetry),
            processingTimeMs);
    }

    public static HostIncrementalAnalyzeResponseDto MapIncrementalReport(
        string requestId,
        IncrementalAnalysisReport report,
        double processingTimeMs)
    {
        ArgumentNullException.ThrowIfNull(report);

        return new HostIncrementalAnalyzeResponseDto(
            requestId,
            IsSuccess: true,
            report.AppliedVersion,
            report.ResyncRequired,
            report.IsComplete,
            report.ProcessedChunksCount,
            report.PendingChunksCount,
            MapDiagnostics(report.Diagnostics),
            MapStatistics(report.Statistics),
            MapWarnings(report.Warnings),
            MapTelemetry(report.Telemetry),
            processingTimeMs);
    }

    public static HostInspectResponseDto MapInspectionReport(
        string requestId,
        InspectionReport report,
        double processingTimeMs)
    {
        ArgumentNullException.ThrowIfNull(report);

        AnalysisReport analysis = report.Analysis;

        var anchors = new HostOffsetAnchorDto[report.SourceMapAnchors.Count];
        for (int i = 0; i < report.SourceMapAnchors.Count; i++)
        {
            OffsetAnchor a = report.SourceMapAnchors[i];
            anchors[i] = new HostOffsetAnchorDto(a.NormalizedStart, a.RawStart, a.NormalizedLength, a.RawLength);
        }

        var fragments = new HostFragmentDto[report.Fragments.Count];
        for (int i = 0; i < report.Fragments.Count; i++)
        {
            TextFragment f = report.Fragments[i];
            fragments[i] = new HostFragmentDto(f.Text, f.Kind.ToString(), f.EntityKind.ToString(), MapSpan(f.Span));
        }

        var paragraphs = new HostParagraphDto[report.Paragraphs.Count];
        for (int p = 0; p < report.Paragraphs.Count; p++)
            paragraphs[p] = MapParagraph(report.Paragraphs[p]);

        var tokenMorph = new HostTokenMorphologyDto[report.TokenMorphology.Count];
        for (int m = 0; m < report.TokenMorphology.Count; m++)
        {
            InspectedTokenMorphology tm = report.TokenMorphology[m];
            tokenMorph[m] = new HostTokenMorphologyDto(
                tm.DocumentIndex,
                tm.Resolved is not null ? MapMorphologyEntry(tm.Resolved) : null,
                MapMorphologyEntries(tm.Candidates));
        }

        var suppressed = new HostSuppressedDiagnosticDto[report.SuppressedDiagnostics.Count];
        for (int s = 0; s < report.SuppressedDiagnostics.Count; s++)
        {
            SuppressedDiagnostic sd = report.SuppressedDiagnostics[s];
            suppressed[s] = new HostSuppressedDiagnosticDto(MapDiagnostic(sd.Diagnostic), sd.WinningRuleId.Value);
        }

        var traces = new HostSpellCheckTraceDto[report.SpellCheckTraces.Count];
        for (int t = 0; t < report.SpellCheckTraces.Count; t++)
        {
            SpellCheckTrace trace = report.SpellCheckTraces[t];
            var candidateTraces = new HostScoredCandidateTraceDto[trace.Candidates.Count];
            for (int c = 0; c < trace.Candidates.Count; c++)
            {
                ScoredCandidateTrace ct = trace.Candidates[c];
                candidateTraces[c] = new HostScoredCandidateTraceDto(
                    ct.Word,
                    ct.TotalEnergy,
                    ct.EditCost,
                    ct.UnigramPrior,
                    ct.BigramContext,
                    ct.TrigramContext,
                    ct.MorphologicalAgreement,
                    ct.SessionBonus,
                    ct.HeuristicConfidence,
                    ct.TrajectoryPenalty,
                    ct.LexicalFeaturePenalty);
            }

            traces[t] = new HostSpellCheckTraceDto(
                trace.Word,
                MapSpan(trace.Span),
                trace.SkippedAsClaimed,
                trace.SkippedAsNonNative,
                candidateTraces);
        }

        return new HostInspectResponseDto(
            requestId,
            IsSuccess: true,
            MapDiagnostics(analysis.Diagnostics),
            MapStatistics(analysis.Statistics),
            MapWarnings(analysis.Warnings),
            MapTelemetry(analysis.Telemetry),
            report.NormalizedText,
            report.SourceMapIsIdentity,
            anchors,
            fragments,
            paragraphs,
            tokenMorph,
            suppressed,
            traces,
            processingTimeMs);
    }

    public static HostMorphologicalEntryDto[] MapMorphologyEntries(IReadOnlyList<MorphologicalEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count == 0)
            return [];

        var mapped = new HostMorphologicalEntryDto[entries.Count];
        for (int i = 0; i < entries.Count; i++)
            mapped[i] = MapMorphologyEntry(entries[i]);

        return mapped;
    }

    public static HostParadigmDto MapParadigm(ParadigmReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var forms = new HostParadigmFormDto[report.Forms.Count];
        for (int i = 0; i < report.Forms.Count; i++)
            forms[i] = MapParadigmForm(report.Forms[i]);

        return new HostParadigmDto(report.Lemma, forms);
    }

    private static HostDiagnosticDto[] MapDiagnostics(IReadOnlyList<Diagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
            return [];

        var result = new HostDiagnosticDto[diagnostics.Count];
        for (int i = 0; i < diagnostics.Count; i++)
            result[i] = MapDiagnostic(diagnostics[i]);

        return result;
    }

    private static HostDiagnosticDto MapDiagnostic(Diagnostic d)
    {
        var fixes = new HostSuggestedFixDto[d.Fixes.Count];
        for (int i = 0; i < d.Fixes.Count; i++)
        {
            SuggestedFix f = d.Fixes[i];
            var edits = new HostTextEditDto[f.Edits.Count];
            for (int e = 0; e < f.Edits.Count; e++)
            {
                TextEdit edit = f.Edits[e];
                edits[e] = new HostTextEditDto(MapSpan(edit.Span), edit.ReplacementText);
            }

            fixes[i] = new HostSuggestedFixDto(f.Kind.ToString(), edits, f.Confidence, f.DisplayLabelKey);
        }

        return new HostDiagnosticDto(
            d.RuleId.Value,
            d.Category.ToString(),
            d.Severity.ToString(),
            MapSpan(d.Span),
            d.OriginalText,
            fixes,
            d.MessageArgs,
            d.Confidence,
            d.SourceAnalyzer);
    }

    private static HostDocumentStatisticsDto MapStatistics(DocumentStatistics s) =>
        new(
            s.RawCharacterCount,
            s.NormalizedCharacterCount,
            s.TokenCount,
            s.WordCount,
            s.SentenceCount,
            s.ParagraphCount);

    private static HostTelemetryDto? MapTelemetry(TelemetrySnapshot? telemetry) =>
        telemetry is null ? null : new HostTelemetryDto(telemetry.TimingsMs, telemetry.Counters);

    private static HostRuleDescriptorDto MapRuleDescriptor(RuleDescriptor r) =>
        new(
            r.Id.Value,
            r.Category.ToString(),
            r.DefaultSeverity.ToString(),
            r.Scope.ToString(),
            r.ArbitrationPriority,
            r.EnabledByDefault,
            r.Tags is not null ? [.. r.Tags] : null);

    private static HostParagraphDto MapParagraph(Paragraph p)
    {
        var sentences = new HostSentenceDto[p.Sentences.Count];
        for (int s = 0; s < p.Sentences.Count; s++)
        {
            Sentence sent = p.Sentences[s];
            var tokens = new HostTokenDto[sent.Tokens.Count];
            for (int t = 0; t < sent.Tokens.Count; t++)
            {
                Token tok = sent.Tokens[t];
                tokens[t] = new HostTokenDto(
                    tok.Text,
                    tok.NormalizedText,
                    tok.Kind.ToString(),
                    tok.EntityKind.ToString(),
                    MapTokenTraits(tok.Traits),
                    MapSpan(tok.Span),
                    tok.DocumentIndex,
                    tok.SentenceIndex);
            }

            sentences[s] = new HostSentenceDto(sent.SentenceIndex, sent.ParagraphIndex, MapSpan(sent.Span), tokens);
        }

        return new HostParagraphDto(p.ParagraphIndex, MapSpan(p.Span), sentences);
    }

    private static HostMorphologicalEntryDto MapMorphologyEntry(MorphologicalEntry entry)
    {
        if (entry.Tag is UkMorphologyTag uk)
        {
            List<string> features = MapGrammarFeatures(uk.Features);
            return new HostMorphologicalEntryDto(
                entry.Lemma,
                BuildUkrainianSummary(uk, features),
                uk.PartOfSpeech.ToString(),
                uk.Case != GrammarCase.None ? uk.Case.ToString() : null,
                uk.Gender != GrammarGender.None ? uk.Gender.ToString() : null,
                uk.Number != GrammarNumber.None ? uk.Number.ToString() : null,
                uk.Animacy != GrammarAnimacy.None ? uk.Animacy.ToString() : null,
                uk.Aspect != GrammarAspect.None ? uk.Aspect.ToString() : null,
                uk.Tense != GrammarTense.None ? uk.Tense.ToString() : null,
                uk.Person != GrammarPerson.None ? uk.Person.ToString() : null,
                features.Count > 0 ? features : null);
        }

        return new HostMorphologicalEntryDto(entry.Lemma, entry.Tag.GetType().Name);
    }

    private static HostParadigmFormDto MapParadigmForm(ParadigmFormEntry form)
    {
        if (form.Tag is UkMorphologyTag uk)
        {
            List<string> features = MapGrammarFeatures(uk.Features);
            return new HostParadigmFormDto(
                form.Form,
                BuildUkrainianSummary(uk, features),
                uk.PartOfSpeech.ToString(),
                uk.Case != GrammarCase.None ? uk.Case.ToString() : null,
                uk.Gender != GrammarGender.None ? uk.Gender.ToString() : null,
                uk.Number != GrammarNumber.None ? uk.Number.ToString() : null,
                uk.Animacy != GrammarAnimacy.None ? uk.Animacy.ToString() : null,
                uk.Aspect != GrammarAspect.None ? uk.Aspect.ToString() : null,
                uk.Tense != GrammarTense.None ? uk.Tense.ToString() : null,
                uk.Person != GrammarPerson.None ? uk.Person.ToString() : null,
                features.Count > 0 ? features : null);
        }

        return new HostParadigmFormDto(form.Form, form.Tag.GetType().Name);
    }

    private static List<string> MapCapabilities(LanguageCapabilities capabilities)
    {
        var list = new List<string>(6);
        if ((capabilities & LanguageCapabilities.SpellCheck) != 0)
            list.Add(nameof(LanguageCapabilities.SpellCheck));
        if ((capabilities & LanguageCapabilities.GrammarAndStyle) != 0)
            list.Add(nameof(LanguageCapabilities.GrammarAndStyle));
        if ((capabilities & LanguageCapabilities.Morphology) != 0)
            list.Add(nameof(LanguageCapabilities.Morphology));
        if ((capabilities & LanguageCapabilities.ParadigmGeneration) != 0)
            list.Add(nameof(LanguageCapabilities.ParadigmGeneration));
        if ((capabilities & LanguageCapabilities.NgramContextRanking) != 0)
            list.Add(nameof(LanguageCapabilities.NgramContextRanking));
        if ((capabilities & LanguageCapabilities.UserLexicon) != 0)
            list.Add(nameof(LanguageCapabilities.UserLexicon));

        return list;
    }

    private static List<string> MapTokenTraits(TokenTraits traits)
    {
        if (traits == TokenTraits.None)
            return [];

        var list = new List<string>(6);
        if ((traits & TokenTraits.AdjacentToPrevious) != 0)
            list.Add(nameof(TokenTraits.AdjacentToPrevious));
        if ((traits & TokenTraits.AdjacentToNext) != 0)
            list.Add(nameof(TokenTraits.AdjacentToNext));
        if ((traits & TokenTraits.StartsUpper) != 0)
            list.Add(nameof(TokenTraits.StartsUpper));
        if ((traits & TokenTraits.AllUpper) != 0)
            list.Add(nameof(TokenTraits.AllUpper));
        if ((traits & TokenTraits.AllLower) != 0)
            list.Add(nameof(TokenTraits.AllLower));
        if ((traits & TokenTraits.MixedCase) != 0)
            list.Add(nameof(TokenTraits.MixedCase));
        if ((traits & TokenTraits.InvertedCase) != 0)
            list.Add(nameof(TokenTraits.InvertedCase));
        if ((traits & TokenTraits.ContainsCyrillic) != 0)
            list.Add(nameof(TokenTraits.ContainsCyrillic));
        if ((traits & TokenTraits.ContainsLatin) != 0)
            list.Add(nameof(TokenTraits.ContainsLatin));
        if ((traits & TokenTraits.ContainsDigits) != 0)
            list.Add(nameof(TokenTraits.ContainsDigits));
        if ((traits & TokenTraits.ContainsApostrophe) != 0)
            list.Add(nameof(TokenTraits.ContainsApostrophe));
        if ((traits & TokenTraits.ContainsHyphen) != 0)
            list.Add(nameof(TokenTraits.ContainsHyphen));
        if ((traits & TokenTraits.ContainsStressMark) != 0)
            list.Add(nameof(TokenTraits.ContainsStressMark));
        if ((traits & TokenTraits.ContainsRussianOnlyCyrillic) != 0)
            list.Add(nameof(TokenTraits.ContainsRussianOnlyCyrillic));

        return list;
    }

    private static List<string> MapGrammarFeatures(GrammarFeatures features)
    {
        if (features == GrammarFeatures.None)
            return [];

        var list = new List<string>(4);
        if ((features & GrammarFeatures.Abbreviation) != 0)
            list.Add(nameof(GrammarFeatures.Abbreviation));
        if ((features & GrammarFeatures.Bad) != 0)
            list.Add(nameof(GrammarFeatures.Bad));
        if ((features & GrammarFeatures.Substandard) != 0)
            list.Add(nameof(GrammarFeatures.Substandard));
        if ((features & GrammarFeatures.Rare) != 0)
            list.Add(nameof(GrammarFeatures.Rare));
        if ((features & GrammarFeatures.Colloquial) != 0)
            list.Add(nameof(GrammarFeatures.Colloquial));
        if ((features & GrammarFeatures.Archaic) != 0)
            list.Add(nameof(GrammarFeatures.Archaic));
        if ((features & GrammarFeatures.Slang) != 0)
            list.Add(nameof(GrammarFeatures.Slang));
        if ((features & GrammarFeatures.Alternative) != 0)
            list.Add(nameof(GrammarFeatures.Alternative));
        if ((features & GrammarFeatures.Vulgar) != 0)
            list.Add(nameof(GrammarFeatures.Vulgar));
        if ((features & GrammarFeatures.Obscene) != 0)
            list.Add(nameof(GrammarFeatures.Obscene));
        if ((features & GrammarFeatures.Orthography92) != 0)
            list.Add(nameof(GrammarFeatures.Orthography92));
        if ((features & GrammarFeatures.Orthography19) != 0)
            list.Add(nameof(GrammarFeatures.Orthography19));
        if ((features & GrammarFeatures.Variant) != 0)
            list.Add(nameof(GrammarFeatures.Variant));

        return list;
    }

    private static string BuildUkrainianSummary(UkMorphologyTag tag, List<string> features)
    {
        var sb = new StringBuilder(tag.PartOfSpeech.ToString());

        if (tag.Case != GrammarCase.None)
            sb.Append(" | ").Append(tag.Case);
        if (tag.Gender != GrammarGender.None)
            sb.Append(" | ").Append(tag.Gender);
        if (tag.Number != GrammarNumber.None)
            sb.Append(" | ").Append(tag.Number);
        if (tag.Animacy != GrammarAnimacy.None)
            sb.Append(" | ").Append(tag.Animacy);
        if (tag.Aspect != GrammarAspect.None)
            sb.Append(" | ").Append(tag.Aspect);
        if (tag.Tense != GrammarTense.None)
            sb.Append(" | ").Append(tag.Tense);
        if (tag.Person != GrammarPerson.None)
            sb.Append(" | ").Append(tag.Person);

        if (features.Count > 0)
            sb.Append(" [").Append(string.Join(", ", features)).Append(']');

        return sb.ToString();
    }

    private static HostTextSpanDto MapSpan(TextSpan span) =>
        new(span.Start, span.Length);

    private static string FormatErrorParameter(object value) => value switch
    {
        string s => s,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };
}
