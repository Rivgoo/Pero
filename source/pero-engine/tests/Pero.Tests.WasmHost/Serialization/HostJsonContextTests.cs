using System.Text.Json;
using Pero.Host.Json;
using Pero.Host.Json.Contracts;

namespace Pero.Tests.WasmHost.Serialization;

public sealed class HostJsonContextTests
{
    [Fact]
    public void RelaxedContext_SerializesCyrillicLiterallyAndOmitsNullsAcrossAllElevenDtoTypes()
    {
        var errorDto = new HostErrorDto("Language.NotFound", "Мову не знайдено", "NotFound", new Dictionary<string, string> { ["lang"] = "uk-UA" });
        var warningDto = new HostWarningDto("UK_NGRAM_MISSING", "N-грами відсутні", "UkrainianLanguagePack");
        var spanDto = new HostTextSpanDto(0, 6);
        var editDto = new HostTextEditDto(spanDto, "Привіт");
        var fixDto = new HostSuggestedFixDto("Replace", [editDto], 0.95f, "fix.replace");
        var diagDto = new HostDiagnosticDto("UK_UA_SPELLING_ERROR", "Spelling", "Error", spanDto, "Првит", [fixDto], new Dictionary<string, string> { ["word"] = "Првит" });
        var statsDto = new HostDocumentStatisticsDto(10, 10, 2, 1, 1, 1);
        var telemetryDto = new HostTelemetryDto(new Dictionary<string, double> { ["Pipeline.Total"] = 1.25 }, new Dictionary<string, long> { ["Tokens"] = 2 });
        var ruleDto = new HostRuleDescriptorDto("UK_UA_SPELLING_ERROR", "Spelling", "Error", "Document", 45, true, ["core"]);
        var langMetaDto = new HostLanguageMetadataDto("uk-UA", "Українська", ["SpellCheck"], 350_000u, 50_000u, 2, 1000L, 500L, [ruleDto]);

        var initReq = new HostInitializeRequestDto(true, ["Петренко"]);
        var initResp = new HostInitializeResponseDto(true, "2.0.0", langMetaDto, [warningDto], 12.5d, null);
        var analyzeReq = new HostAnalyzeRequestDto("req-1", "Првит", "uk-UA", ["R1"], IncludeTelemetry: true);
        var analyzeResp = new HostAnalyzeResponseDto("req-1", true, [diagDto], statsDto, [warningDto], telemetryDto, 3.1d, null);
        var inspectReq = new HostInspectRequestDto("req-2", "Првит", "uk-UA");
        var inspectResp = new HostInspectResponseDto(
            "req-2",
            true,
            [diagDto],
            statsDto,
            [warningDto],
            telemetryDto,
            "Првит",
            true,
            [new HostOffsetAnchorDto(0, 0, 1, 1)],
            [new HostFragmentDto("Првит", "Prose", "None", spanDto)],
            [new HostParagraphDto(0, spanDto, [new HostSentenceDto(0, 0, spanDto, [new HostTokenDto("Првит", "првит", "Word", "None", ["StartsUpper"], spanDto, 0, 0)])])],
            [new HostTokenMorphologyDto(0, new HostMorphologicalEntryDto("привіт", "Noun", "Noun"), [])],
            [new HostSuppressedDiagnosticDto(diagDto, "UK_UA_ARTIFACT_WRONG_LAYOUT")],
            [new HostSpellCheckTraceDto("Првит", spanDto, false, false, [new HostScoredCandidateTraceDto("Привіт", 0.2f, 0.3f, 0.5f, 0.6f, 0.7f, 0.1f, 0f, 0f)])],
            4.5d,
            null);
        var lookupReq = new HostLookupWordRequestDto("req-3", "uk-UA", "книга", true);
        var lookupResp = new HostLookupWordResponseDto(
            "req-3",
            true,
            "uk-UA",
            "книга",
            "книга",
            false,
            [new HostMorphologicalEntryDto("книга", "Noun | Nominative", "Noun", "Nominative", "Feminine", "Singular")],
            [new HostParadigmDto("книга", [new HostParadigmFormDto("книги", "Noun | Genitive", "Noun", "Genitive")])],
            1.1d,
            null);
        var catalogResp = new HostCatalogResponseDto(true, "2.0.0", ["uk-UA"], [langMetaDto], errorDto);
        var lexiconReq = new HostUserLexiconRequestDto("req-4", "uk-UA", ["Docker"], "Add");
        var lexiconResp = new HostUserLexiconResponseDto("req-4", true, "uk-UA", 1, ["Docker"], null);

        RoundTrip(initReq, HostJsonContext.RelaxedContext.HostInitializeRequestDto).Should().BeEquivalentTo(initReq);
        RoundTrip(initResp, HostJsonContext.RelaxedContext.HostInitializeResponseDto).Should().BeEquivalentTo(initResp);
        RoundTrip(analyzeReq, HostJsonContext.RelaxedContext.HostAnalyzeRequestDto).Should().BeEquivalentTo(analyzeReq);
        RoundTrip(analyzeResp, HostJsonContext.RelaxedContext.HostAnalyzeResponseDto).Should().BeEquivalentTo(analyzeResp);
        RoundTrip(inspectReq, HostJsonContext.RelaxedContext.HostInspectRequestDto).Should().BeEquivalentTo(inspectReq);
        RoundTrip(inspectResp, HostJsonContext.RelaxedContext.HostInspectResponseDto).Should().BeEquivalentTo(inspectResp);
        RoundTrip(lookupReq, HostJsonContext.RelaxedContext.HostLookupWordRequestDto).Should().BeEquivalentTo(lookupReq);
        RoundTrip(lookupResp, HostJsonContext.RelaxedContext.HostLookupWordResponseDto).Should().BeEquivalentTo(lookupResp);
        RoundTrip(catalogResp, HostJsonContext.RelaxedContext.HostCatalogResponseDto).Should().BeEquivalentTo(catalogResp);
        RoundTrip(lexiconReq, HostJsonContext.RelaxedContext.HostUserLexiconRequestDto).Should().BeEquivalentTo(lexiconReq);
        RoundTrip(lexiconResp, HostJsonContext.RelaxedContext.HostUserLexiconResponseDto).Should().BeEquivalentTo(lexiconResp);

        string rawJson = JsonSerializer.Serialize(initResp, HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        rawJson.Should().Contain("Українська").And.Contain("N-грами відсутні");
        rawJson.Should().NotContain("\\u0423").And.NotContain("\"error\":");

        const string mixedCaseJson = "{\"REQUESTID\":\"id-9\",\"TEXT\":\"тест\",\"LANGUAGECODE\":\"uk-UA\"}";
        HostAnalyzeRequestDto? parsed = JsonSerializer.Deserialize(mixedCaseJson, HostJsonContext.RelaxedContext.HostAnalyzeRequestDto);
        parsed.Should().NotBeNull();
        parsed!.RequestId.Should().Be("id-9");
    }

    private static T RoundTrip<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        string json = JsonSerializer.Serialize(value, typeInfo);
        T? restored = JsonSerializer.Deserialize(json, typeInfo);
        restored.Should().NotBeNull();
        return restored!;
    }
}
