using System.Text.Json;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Observability;
using Pero.Core.Resources;
using Pero.Host.Json;
using Pero.Host.Json.Contracts;
using Pero.Languages.Uk_UA;
using Pero.Testing.Shared.Fakes;

namespace Pero.Tests.WasmHost.Host;

public sealed class JsonEngineHostTests
{
    [Fact]
    public async Task MethodsBeforeInitialization_AndMalformedRequests_PreserveRequestIdAndReportExpectedErrors()
    {
        using var host = new JsonEngineHost();

        // Uninitialized checks preserve RequestId
        HostAnalyzeResponseDto uninitAnalyze = Deserialize(
            host.Analyze("""{"requestId":"an-1","text":"Привіт","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        uninitAnalyze.IsSuccess.Should().BeFalse();
        uninitAnalyze.RequestId.Should().Be("an-1");
        uninitAnalyze.Error!.Code.Should().Be("Language.NotInitialized");

        HostInspectResponseDto uninitInspect = Deserialize(
            host.Inspect("""{"requestId":"in-1","text":"Привіт","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostInspectResponseDto);
        uninitInspect.IsSuccess.Should().BeFalse();
        uninitInspect.RequestId.Should().Be("in-1");
        uninitInspect.Error!.Code.Should().Be("Language.NotInitialized");

        HostLookupWordResponseDto uninitLookup = Deserialize(
            host.LookupWord("""{"requestId":"lk-1","word":"книга","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostLookupWordResponseDto);
        uninitLookup.IsSuccess.Should().BeFalse();
        uninitLookup.RequestId.Should().Be("lk-1");
        uninitLookup.Error!.Code.Should().Be("Language.NotInitialized");

        HostCatalogResponseDto uninitCatalog = Deserialize(
            host.GetCatalog(),
            HostJsonContext.RelaxedContext.HostCatalogResponseDto);
        uninitCatalog.IsSuccess.Should().BeFalse();
        uninitCatalog.Error!.Code.Should().Be("Language.NotInitialized");

        HostUserLexiconResponseDto uninitLex = Deserialize(
            host.UpdateUserLexicon("""{"requestId":"ul-1","languageCode":"uk-UA","words":["x"],"operation":"Add"}"""),
            HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
        uninitLex.IsSuccess.Should().BeFalse();
        uninitLex.RequestId.Should().Be("ul-1");
        uninitLex.Error!.Code.Should().Be("Language.NotInitialized");

        // Truncated/invalid JSON & empty payload preserve extracted requestId when JSON parses, or return Transport error
        HostAnalyzeResponseDto emptyPayload = Deserialize(host.Analyze("   "), HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        emptyPayload.Error!.Code.Should().Be("Transport.EmptyPayload");

        HostAnalyzeResponseDto nullPayload = Deserialize(host.Analyze("null"), HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        nullPayload.Error!.Code.Should().Be("Transport.NullPayload");

        HostAnalyzeResponseDto badJson = Deserialize(host.Analyze("""{"requestId":"bad-1","text": """), HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        badJson.Error!.Code.Should().Be("Transport.InvalidJson");

        // Complete valid JSON missing required property ("text" or wrong type) triggers JsonException after TryExtractRequestId reads requestId!
        HostAnalyzeResponseDto typeMismatchWithReqId = Deserialize(
            host.Analyze("""{"requestId":"req-preserve-99","text":12345,"languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        typeMismatchWithReqId.IsSuccess.Should().BeFalse();
        typeMismatchWithReqId.RequestId.Should().Be("req-preserve-99");
        typeMismatchWithReqId.Error!.Code.Should().Be("Transport.InvalidJson");

        HostInitializeResponseDto badInitOptions = Deserialize(
            await host.InitializeAsync("{invalid json"),
            HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        badInitOptions.IsSuccess.Should().BeFalse();
        badInitOptions.Error!.Code.Should().Be("Transport.InvalidJson");
    }

    [Fact]
    public async Task InitializeAsync_FailureResetsGateForRetry_AndSixteenConcurrentCallsInitOnce()
    {
        int calls = 0;
        IResourceProvider embedded = UkrainianLanguagePack.CreateEmbeddedResourceProvider();

        using var retryHost = new JsonEngineHost(
            static () => new UkrainianLanguagePack(),
            () => Interlocked.Increment(ref calls) == 1
                ? new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.perodic")
                : new InMemoryResourceProvider().WithFallback(embedded).WithMissing("uk_UA.perongram"));

        HostInitializeResponseDto firstAttempt = Deserialize(
            await retryHost.InitializeAsync(),
            HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        firstAttempt.IsSuccess.Should().BeFalse();
        firstAttempt.Error!.Code.Should().Be("Resource.Missing");

        // Second attempt recovers cleanly and forwards degraded N-gram warning DTO!
        HostInitializeResponseDto retryAttempt = Deserialize(
            await retryHost.InitializeAsync(),
            HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        retryAttempt.IsSuccess.Should().BeTrue();
        retryAttempt.Warnings.Should().ContainSingle().Which.Code.Should().Be("UK_NGRAM_MISSING");

        // Concurrent single-flight test
        int packBuilds = 0;
        using var concurrentHost = new JsonEngineHost(
            () => new CountingUkrainianPack(() => Interlocked.Increment(ref packBuilds)),
            UkrainianLanguagePack.CreateEmbeddedResourceProvider);

        Task<string>[] initTasks = Enumerable.Range(0, 16)
            .Select(_ => concurrentHost.InitializeAsync("""{"enableDebugLogging":false,"userLexiconWords":["ПершеСлово"]}"""))
            .ToArray();

        string[] responses = await Task.WhenAll(initTasks);
        responses.Should().AllSatisfy(json =>
        {
            HostInitializeResponseDto dto = Deserialize(json, HostJsonContext.RelaxedContext.HostInitializeResponseDto);
            dto.IsSuccess.Should().BeTrue();
        });
        packBuilds.Should().Be(1);
    }

    [Fact]
    public async Task FullHostLifecycle_CatalogAnalyzeInspectLookupUserLexiconAndDispose_WorkEndToEnd()
    {
        using var host = new JsonEngineHost();

        HostInitializeResponseDto initResp = Deserialize(
            await host.InitializeAsync("""{"enableDebugLogging":false,"userLexiconWords":["Спецтермін"]}"""),
            HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        initResp.IsSuccess.Should().BeTrue();
        initResp.Language!.Code.Should().Be("uk-UA");
        initResp.Language.EntryCount.Should().BeGreaterThan(0u);
        initResp.Language.Rules.Should().HaveCount(41);

        // Re-init with updated options updates user lexicon cleanly
        HostInitializeResponseDto reinitResp = Deserialize(
            await host.InitializeAsync("""{"enableDebugLogging":true,"userLexiconWords":["Спецтермін","ДругийТермін"]}"""),
            HostJsonContext.RelaxedContext.HostInitializeResponseDto);
        reinitResp.IsSuccess.Should().BeTrue();
        host.SetDebugLogging(false);

        // Catalog
        HostCatalogResponseDto catalog = Deserialize(host.GetCatalog(), HostJsonContext.RelaxedContext.HostCatalogResponseDto);
        catalog.IsSuccess.Should().BeTrue();
        catalog.RegisteredLanguages.Should().Contain("uk-UA");
        catalog.Languages.Should().ContainSingle().Which.Rules.Should().HaveCount(41);

        // Analyze (telemetry off -> null; telemetry on -> populated; user lexicon word skipped)
        HostAnalyzeResponseDto analyzeNoTel = Deserialize(
            host.Analyze("""{"requestId":"a1","text":"Спецтермін і 10–20.","languageCode":"uk-UA","includeTelemetry":false}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        analyzeNoTel.IsSuccess.Should().BeTrue();
        analyzeNoTel.Diagnostics.Should().BeEmpty();
        analyzeNoTel.Telemetry.Should().BeNull();

        HostAnalyzeResponseDto analyzeWithTel = Deserialize(
            host.Analyze("""{"requestId":"a2","text":"Це првит.","languageCode":"uk-UA","includeTelemetry":true}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        analyzeWithTel.IsSuccess.Should().BeTrue();
        analyzeWithTel.Telemetry.Should().NotBeNull();
        analyzeWithTel.Telemetry!.TimingsMs.Should().ContainKey("Pipeline.Total");
        analyzeWithTel.Diagnostics.Should().ContainSingle().Which.RuleId.Should().Be("UK_UA_SPELLING_ERROR");

        // Invalid LanguageCode & Profile validation errors preserve RequestId
        HostAnalyzeResponseDto badLang = Deserialize(
            host.Analyze("""{"requestId":"a3","text":"тест","languageCode":"bad!"}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        badLang.RequestId.Should().Be("a3");
        badLang.Error!.Code.Should().Be("Language.InvalidCode");

        HostAnalyzeResponseDto badProfile = Deserialize(
            host.Analyze("""{"requestId":"a4","text":"тест","languageCode":"uk-UA","disabledCategories":["Bogus"]}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        badProfile.RequestId.Should().Be("a4");
        badProfile.Error!.Code.Should().Be("Profile.InvalidCategory");

        // Inspect
        HostInspectResponseDto inspect = Deserialize(
            host.Inspect("""{"requestId":"i1","text":"\uFEFFМаленькаЛітера прaво.","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostInspectResponseDto);
        inspect.IsSuccess.Should().BeTrue();
        inspect.SourceMapIsIdentity.Should().BeFalse();
        inspect.SourceMapAnchors.Should().ContainSingle();
        inspect.Paragraphs.Should().ContainSingle();
        inspect.SuppressedDiagnostics.Should().Contain(s => s.Diagnostic.RuleId == "UK_UA_CASE_MIXED");
        inspect.SpellCheckTraces.Should().Contain(t => t.Word == "прaво" && t.SkippedAsClaimed);

        // LookupWord (with paradigm & without paradigm & missing)
        HostLookupWordResponseDto lookupWithPara = Deserialize(
            host.LookupWord("""{"requestId":"l1","languageCode":"uk-UA","word":"книги","includeParadigm":true}"""),
            HostJsonContext.RelaxedContext.HostLookupWordResponseDto);
        lookupWithPara.IsSuccess.Should().BeTrue();
        lookupWithPara.Entries.Should().NotBeEmpty();
        lookupWithPara.Paradigms.Should().ContainSingle(p => p.Lemma == "книга");

        HostLookupWordResponseDto lookupNoPara = Deserialize(
            host.LookupWord("""{"requestId":"l2","languageCode":"uk-UA","word":"книги","includeParadigm":false}"""),
            HostJsonContext.RelaxedContext.HostLookupWordResponseDto);
        lookupNoPara.IsSuccess.Should().BeTrue();
        lookupNoPara.Paradigms.Should().BeEmpty();

        HostLookupWordResponseDto lookupMissing = Deserialize(
            host.LookupWord("""{"requestId":"l3","languageCode":"uk-UA","word":"квантофібрилятор","includeParadigm":true}"""),
            HostJsonContext.RelaxedContext.HostLookupWordResponseDto);
        lookupMissing.IsSuccess.Should().BeFalse();
        lookupMissing.Error!.Code.Should().Be("Lexicon.WordNotFound");

        // UpdateUserLexicon (Add, Remove, ReplaceAll, Clear, InvalidOperation)
        HostUserLexiconResponseDto addRes = Deserialize(
            host.UpdateUserLexicon("""{"requestId":"u1","languageCode":"uk-UA","words":["Неологізм"],"operation":"Add"}"""),
            HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
        addRes.IsSuccess.Should().BeTrue();
        addRes.Words.Should().Contain("Неологізм");

        HostAnalyzeResponseDto acceptedAfterAdd = Deserialize(
            host.Analyze("""{"requestId":"a5","text":"Неологізм працює.","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        acceptedAfterAdd.Diagnostics.Should().BeEmpty();

        HostUserLexiconResponseDto removeRes = Deserialize(
            host.UpdateUserLexicon("""{"requestId":"u2","languageCode":"uk-UA","words":["Спецтермін"],"operation":"Remove"}"""),
            HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
        removeRes.Words.Should().NotContain("Спецтермін");

        HostUserLexiconResponseDto clearRes = Deserialize(
            host.UpdateUserLexicon("""{"requestId":"u3","languageCode":"uk-UA","words":[],"operation":"Clear"}"""),
            HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
        clearRes.WordCount.Should().Be(0);

        HostUserLexiconResponseDto badOpRes = Deserialize(
            host.UpdateUserLexicon("""{"requestId":"u4","languageCode":"uk-UA","words":[],"operation":"DropAll"}"""),
            HostJsonContext.RelaxedContext.HostUserLexiconResponseDto);
        badOpRes.IsSuccess.Should().BeFalse();
        badOpRes.Error!.Code.Should().Be("Lexicon.InvalidOperation");

        // Dispose idempotently and verify post-dispose Engine.Disposed
        host.Dispose();
        host.Dispose();

        HostAnalyzeResponseDto afterDispose = Deserialize(
            host.Analyze("""{"requestId":"a6","text":"тест","languageCode":"uk-UA"}"""),
            HostJsonContext.RelaxedContext.HostAnalyzeResponseDto);
        afterDispose.RequestId.Should().Be("a6");
        afterDispose.Error!.Code.Should().Be("Engine.Disposed");
    }

    private static T Deserialize<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        T? parsed = JsonSerializer.Deserialize(json, typeInfo);
        parsed.Should().NotBeNull();
        return parsed!;
    }

    private sealed class CountingUkrainianPack(Action onBuild) : ILanguagePack
    {
        private readonly UkrainianLanguagePack _inner = new();

        public LanguageCode Code => _inner.Code;
        public string NativeName => _inner.NativeName;
        public LanguageCapabilities Capabilities => _inner.Capabilities;

        public Task<Result<ILanguageRuntime>> BuildRuntimeAsync(
            IResourceProvider resourceProvider,
            IPeroLogger logger,
            CancellationToken cancellationToken = default)
        {
            onBuild();
            return _inner.BuildRuntimeAsync(resourceProvider, logger, cancellationToken);
        }
    }
}
