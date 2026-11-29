using Pero.Core.Common.Errors;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tests.Languages.Uk_UA.Tools.Console.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.UI;

[Collection(SequentialConsoleCollection.Name)]
public sealed class ConsoleInterfaceTests
{
    private readonly ConsoleInterface _ui = new();

    [Fact]
    public void ShowMethods_FormatHeadersMessagesWarningsErrorsAndValidationDetails()
    {
        TextWriter originalOut = System.Console.Out;
        using var writer = new StringWriter();

        try
        {
            System.Console.SetOut(writer);

            _ui.ShowHeader("Test Console Header");
            _ui.ShowMessage("Plain info line");
            _ui.ShowWarning("Careful warning");
            _ui.ShowError("Simple error text");
            _ui.ShowError(Error.Format("Test.Fmt", "Corrupt file"));
            _ui.ShowError(ValidationError.FromErrors([new FieldError("MinFreq", ValidationRuleCodes.MustBePositive, "Must be > 0")]));
            _ui.ShowSuccess("Done cleanly");

            string text = writer.ToString();
            text.Should().Contain("Test Console Header");
            text.Should().Contain("Plain info line");
            text.Should().Contain("[WARNING] Careful warning");
            text.Should().Contain("[ERROR] Simple error text");
            text.Should().Contain("[ERROR] [Test.Fmt] (Format) Corrupt file");
            text.Should().Contain("[ERROR] [Validation.General] (Validation)");
            text.Should().Contain("- [MinFreq.MustBePositive] Must be > 0");
            text.Should().Contain("[SUCCESS] Done cleanly");
        }
        finally
        {
            System.Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void PromptMethodsAndSelectOption_HandleDefaultsRetriesAndValidSelections()
    {
        TextReader originalIn = System.Console.In;
        TextWriter originalOut = System.Console.Out;

        string scriptedInput = string.Join('\n',
            "raw value",                // PromptInput
            "",                         // PromptWithDefault -> default
            "  custom  ",               // PromptWithDefault -> trimmed custom
            "maybe", "yes",             // PromptYesNo -> invalid then true
            "",                         // PromptYesNo -> default false
            "n",                        // PromptYesNo -> false
            "",                         // PromptForInteger -> default 10
            "abc", "0", "99", "7",      // PromptForInteger -> retries then 7
            "",                         // PromptForDouble -> default 2.5
            "NaN", "0.5", "20.0", "3.25", // PromptForDouble -> retries then 3.25
            "",                         // PromptEnum -> default ForceReuse
            "9", "3",                   // PromptEnum -> invalid then ForceReuse (3rd item, 1-based)
            "0", "5", "2");             // SelectOption -> invalid then index 1

        using var reader = new StringReader(scriptedInput + "\n");
        using var writer = new StringWriter();

        try
        {
            System.Console.SetIn(reader);
            System.Console.SetOut(writer);

            _ui.PromptInput("Enter").Should().Be("raw value");
            _ui.PromptWithDefault("Path", "fallback").Should().Be("fallback");
            _ui.PromptWithDefault("Path", "fallback").Should().Be("custom");

            _ui.PromptYesNo("Confirm?", defaultValue: false).Should().BeTrue();
            _ui.PromptYesNo("Default false?", defaultValue: false).Should().BeFalse();
            _ui.PromptYesNo("Explicit no?", defaultValue: true).Should().BeFalse();

            _ui.PromptForInteger("Threads", 1, 16, defaultValue: 10).Should().Be(10);
            _ui.PromptForInteger("Threads", 1, 16).Should().Be(7);

            _ui.PromptForDouble("Denominator", 1.0d, 10.0d, defaultValue: 2.5d).Should().Be(2.5d);
            _ui.PromptForDouble("Denominator", 1.0d, 10.0d).Should().Be(3.25d);

            _ui.PromptEnum("Policy", FrequencyCachePolicy.ForceReuse).Should().Be(FrequencyCachePolicy.ForceReuse);
            _ui.PromptEnum("Policy", FrequencyCachePolicy.Auto).Should().Be(FrequencyCachePolicy.ForceReuse);

            _ui.SelectOption("Empty", []).Should().Be(-1);
            _ui.SelectOption("Pick", ["Alpha", "Beta"]).Should().Be(1);

            writer.ToString().Should().Contain("[ERROR] Invalid");
        }
        finally
        {
            System.Console.SetIn(originalIn);
            System.Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void ExecuteWithCancellation_AndGuards_BehaveAsContracted()
    {
        bool invoked = false;
        _ui.ExecuteWithCancellation(ct =>
        {
            ct.IsCancellationRequested.Should().BeFalse();
            invoked = true;
        });
        invoked.Should().BeTrue();

        ((Action)(() => _ui.ShowHeader(" "))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => _ui.PromptForInteger("Count", 10, 5))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ui.PromptForDouble("Rate", 10d, 5d))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ui.ExecuteWithCancellation(null!))).Should().ThrowExactly<ArgumentNullException>();
    }
}
