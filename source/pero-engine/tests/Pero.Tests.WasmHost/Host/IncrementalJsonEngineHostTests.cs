using System.Text.Json;
using Pero.Host.Json;
using Pero.Host.Json.Contracts;

namespace Pero.Tests.WasmHost.Host;

public sealed class IncrementalJsonEngineHostTests
{
    [Fact]
    public async Task AnalyzeIncremental_SupportsFullProgressiveDeltaResyncAndValidationErrors()
    {
        using var host = new JsonEngineHost();

        // Pre-init check preserves RequestId
        HostIncrementalAnalyzeResponseDto uninit = Deserialize(
            host.AnalyzeIncremental("""{"requestId":"inc-0","sessionKey":"s1","baseVersion":0,"targetVersion":1,"mode":"Full","languageCode":"uk-UA","fullText":"Првит."}"""),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);

        uninit.IsSuccess.Should().BeFalse();
        uninit.RequestId.Should().Be("inc-0");
        uninit.Error!.Code.Should().Be("Language.NotInitialized");

        await host.InitializeAsync("""{"enableDebugLogging":false}""");

        // Invalid mode, missing fullText on Full, & empty sessionKey checks
        HostIncrementalAnalyzeResponseDto badMode = Deserialize(
            host.AnalyzeIncremental("""{"requestId":"inc-bad-mode","sessionKey":"s1","baseVersion":0,"targetVersion":1,"mode":"99","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);
        badMode.IsSuccess.Should().BeFalse();
        badMode.RequestId.Should().Be("inc-bad-mode");
        badMode.Error!.Code.Should().Be("Incremental.InvalidSyncMode");

        HostIncrementalAnalyzeResponseDto missingFullText = Deserialize(
            host.AnalyzeIncremental("""{"requestId":"inc-null-full","sessionKey":"s1","baseVersion":0,"targetVersion":1,"mode":"Full","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);
        missingFullText.IsSuccess.Should().BeFalse();
        missingFullText.Error!.Code.Should().Be("Incremental.MissingFullText");

        HostIncrementalAnalyzeResponseDto missingSession = Deserialize(
            host.AnalyzeIncremental("""{"requestId":"inc-empty-sess","sessionKey":"","baseVersion":0,"targetVersion":1,"mode":"Full","languageCode":"uk-UA","fullText":"Привіт."}"""),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);
        missingSession.IsSuccess.Should().BeFalse();
        missingSession.Error!.Code.Should().Be("Incremental.EmptySessionKey");

        // Cold Full progressive slice with tiny TimeBudgetMs -> partial + Continue -> Complete
        const string fullText = "Перший абзац про првит.\n\nДругий абзац про кнга.\n\nТретій абзац чистий.";
        var fullReq = new HostIncrementalAnalyzeRequestDto(
            RequestId: "inc-full-1",
            SessionKey: "tab-42",
            BaseVersion: 0,
            TargetVersion: 1,
            Mode: "Full",
            LanguageCode: "uk-UA",
            FullText: fullText,
            Viewport: new HostViewportHintDto(0, 0, 20),
            TimeBudgetMs: 0.0001,
            IncludeTelemetry: true);

        HostIncrementalAnalyzeResponseDto step1 = Deserialize(
            host.AnalyzeIncremental(JsonSerializer.Serialize(fullReq, HostJsonContext.RelaxedContext.HostIncrementalAnalyzeRequestDto)),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);

        step1.IsSuccess.Should().BeTrue();
        step1.AppliedVersion.Should().Be(1);
        step1.ResyncRequired.Should().BeFalse();
        step1.IsComplete.Should().BeFalse();
        step1.ProcessedChunksCount.Should().Be(1);
        step1.PendingChunksCount.Should().Be(2);

        HostIncrementalAnalyzeResponseDto current = step1;
        int guard = 0;
        while (!current.IsComplete && guard++ < 10)
        {
            var contReq = new HostIncrementalAnalyzeRequestDto(
                RequestId: $"inc-cont-{guard}",
                SessionKey: "tab-42",
                BaseVersion: 1,
                TargetVersion: 1,
                Mode: "Continue",
                LanguageCode: "uk-UA",
                TimeBudgetMs: 5000.0);

            current = Deserialize(
                host.AnalyzeIncremental(JsonSerializer.Serialize(contReq, HostJsonContext.RelaxedContext.HostIncrementalAnalyzeRequestDto)),
                HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);
        }

        current.IsComplete.Should().BeTrue();
        current.PendingChunksCount.Should().Be(0);
        current.Diagnostics.Should().HaveCount(2);

        // Delta fixing "првит" -> "привіт"
        int typoStart = fullText.IndexOf("првит", StringComparison.Ordinal);
        string updatedText = string.Concat(fullText.AsSpan(0, typoStart), "привіт", fullText.AsSpan(typoStart + 5));
        uint updatedHash = ComputeFnv1a32(updatedText);

        var deltaReq = new HostIncrementalAnalyzeRequestDto(
            RequestId: "inc-delta-2",
            SessionKey: "tab-42",
            BaseVersion: 1,
            TargetVersion: 2,
            Mode: "Delta",
            LanguageCode: "uk-UA",
            Edit: new HostIncrementalEditDto(typoStart, 5, "привіт"),
            ExpectedRawLength: updatedText.Length,
            ExpectedFnv1a32: updatedHash,
            TimeBudgetMs: 5000.0);

        HostIncrementalAnalyzeResponseDto afterDelta = Deserialize(
            host.AnalyzeIncremental(JsonSerializer.Serialize(deltaReq, HostJsonContext.RelaxedContext.HostIncrementalAnalyzeRequestDto)),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);

        afterDelta.IsSuccess.Should().BeTrue();
        afterDelta.AppliedVersion.Should().Be(2);
        afterDelta.ResyncRequired.Should().BeFalse();
        afterDelta.IsComplete.Should().BeTrue();
        afterDelta.ProcessedChunksCount.Should().Be(1);
        afterDelta.Diagnostics.Should().ContainSingle().Which.OriginalText.Should().Be("кнга");

        // Desynced delta -> ResyncRequired
        var badHashReq = deltaReq with
        {
            RequestId = "inc-bad-hash",
            BaseVersion = 2,
            TargetVersion = 3,
            Edit = new HostIncrementalEditDto(0, 0, "а"),
            ExpectedFnv1a32 = 12345u
        };

        HostIncrementalAnalyzeResponseDto resyncResp = Deserialize(
            host.AnalyzeIncremental(JsonSerializer.Serialize(badHashReq, HostJsonContext.RelaxedContext.HostIncrementalAnalyzeRequestDto)),
            HostJsonContext.RelaxedContext.HostIncrementalAnalyzeResponseDto);

        resyncResp.IsSuccess.Should().BeTrue();
        resyncResp.ResyncRequired.Should().BeTrue();
        resyncResp.IsComplete.Should().BeFalse();

        // Serialization round-trip check
        string serializedReq = JsonSerializer.Serialize(deltaReq, HostJsonContext.RelaxedContext.HostIncrementalAnalyzeRequestDto);
        serializedReq.Should().Contain("привіт");
        HostIncrementalAnalyzeRequestDto roundTripped = Deserialize(serializedReq, HostJsonContext.RelaxedContext.HostIncrementalAnalyzeRequestDto);
        roundTripped.Should().BeEquivalentTo(deltaReq);
    }

    private static uint ComputeFnv1a32(string text)
    {
        uint hash = 2166136261u;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            hash ^= (byte)(c & 0xFF);
            hash *= 16777619u;
            hash ^= (byte)(c >> 8);
            hash *= 16777619u;
        }

        return hash;
    }

    private static T Deserialize<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        T? parsed = JsonSerializer.Deserialize(json, typeInfo);
        parsed.Should().NotBeNull();
        return parsed!;
    }
}
