using System.Text.Json;
using Pero.Core.Diagnostics;
using Pero.Languages.Uk_UA;

namespace Pero.Tests.WasmHost.Contracts;

public sealed class BrowserLocaleContractParityTests
{
    private static readonly string[] _requiredFixKeys =
    [
        "fix.delete_symbol",
        "fix.delete_whitespace",
        "fix.insert",
        "fix.add_to_dictionary"
    ];

    [Fact]
    public void BrowserUkLocale_MaintainsExactBijectiveParityWithUkrainianRuleCatalogAndCoreEnums()
    {
        string ukJsonPath = ResolveBrowserUkLocalePath();
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(ukJsonPath));
        JsonElement root = doc.RootElement;

        // 1. Rules 1-to-1 bijective parity (41 rules, zero missing, zero orphaned)
        JsonElement rulesObj = root.GetProperty("rules");
        var jsonRuleKeys = new List<string>();

        foreach (JsonProperty prop in rulesObj.EnumerateObject())
        {
            jsonRuleKeys.Add(prop.Name);
            prop.Value.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace($"rule '{prop.Name}' needs a Ukrainian title");
            prop.Value.GetProperty("description").GetString().Should().NotBeNullOrWhiteSpace($"rule '{prop.Name}' needs a Ukrainian description");
        }

        string[] engineRuleIds = UkrainianRuleCatalog.AllRules.Select(static r => r.Id.Value).ToArray();
        jsonRuleKeys.Should().BeEquivalentTo(engineRuleIds);

        // 2. Categories parity (every DiagnosticCategory except None)
        JsonElement categoriesObj = root.GetProperty("categories");
        string[] jsonCategories = categoriesObj.EnumerateObject().Select(static p => p.Name).ToArray();
        string[] expectedCategories = Enum.GetValues<DiagnosticCategory>()
            .Where(static c => c != DiagnosticCategory.None)
            .Select(static c => c.ToString())
            .ToArray();

        jsonCategories.Should().BeEquivalentTo(expectedCategories);

        // 3. Severities parity
        JsonElement severitiesObj = root.GetProperty("severities");
        string[] jsonSeverities = severitiesObj.EnumerateObject().Select(static p => p.Name).ToArray();
        string[] expectedSeverities = Enum.GetValues<DiagnosticSeverity>()
            .Select(static s => s.ToString())
            .ToArray();

        jsonSeverities.Should().BeEquivalentTo(expectedSeverities);

        // 4. Required Fix DisplayLabelKeys emitted by analyzers
        JsonElement fixesObj = root.GetProperty("fixes");
        string[] jsonFixKeys = fixesObj.EnumerateObject().Select(static p => p.Name).ToArray();
        jsonFixKeys.Should().Contain(_requiredFixKeys);
    }

    private static string ResolveBrowserUkLocalePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        for (int depth = 0; depth < 12 && dir is not null; depth++)
        {
            string candidate = Path.Combine(
                dir.FullName,
                "source",
                "pero-browser",
                "src",
                "core",
                "i18n",
                "locales",
                "uk.json");

            if (File.Exists(candidate))
                return candidate;

            dir = dir.Parent;
        }

        throw new FileNotFoundException("Could not locate 'source/pero-browser/src/core/i18n/locales/uk.json' from test base directory.");
    }
}
