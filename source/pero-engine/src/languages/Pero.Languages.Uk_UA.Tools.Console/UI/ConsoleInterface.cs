using System.Globalization;
using Pero.Core.Common.Errors;

namespace Pero.Languages.Uk_UA.Tools.Console.UI;

public sealed class ConsoleInterface
{
    public void ShowHeader(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (!System.Console.IsOutputRedirected)
            System.Console.Clear();

        System.Console.WriteLine(new string('=', 80));
        System.Console.WriteLine($" {title}");
        System.Console.WriteLine(new string('=', 80));
        System.Console.WriteLine();
    }

    public void ShowMessage(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        System.Console.WriteLine(message);
    }

    public void ShowWarning(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        ConsoleColor previousColor = System.Console.ForegroundColor;
        System.Console.ForegroundColor = ConsoleColor.Yellow;
        System.Console.WriteLine($"[WARNING] {message}");
        System.Console.ForegroundColor = previousColor;
    }

    public void ShowError(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        ConsoleColor previousColor = System.Console.ForegroundColor;
        System.Console.ForegroundColor = ConsoleColor.Red;
        System.Console.WriteLine($"[ERROR] {message}");
        System.Console.ForegroundColor = previousColor;
    }

    public void ShowError(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        ShowError($"[{error.Code}] ({error.ErrorType}) {error.Description}");

        if (error is ValidationError validationError)
        {
            foreach (Error detail in validationError.Errors)
                ShowError($"  - [{detail.Code}] {detail.Description}");
        }
    }

    public void ShowSuccess(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        ConsoleColor previousColor = System.Console.ForegroundColor;
        System.Console.ForegroundColor = ConsoleColor.Green;
        System.Console.WriteLine($"[SUCCESS] {message}");
        System.Console.ForegroundColor = previousColor;
    }

    public string? PromptInput(string prompt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        System.Console.Write($"{prompt}: ");
        return System.Console.ReadLine();
    }

    public string PromptWithDefault(string prompt, string defaultValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentNullException.ThrowIfNull(defaultValue);

        string hint = string.IsNullOrEmpty(defaultValue) ? "<empty>" : defaultValue;
        System.Console.Write($"{prompt} [default: {hint}]: ");
        string? input = System.Console.ReadLine();
        return string.IsNullOrWhiteSpace(input) ? defaultValue : input.Trim();
    }

    public bool PromptYesNo(string prompt, bool defaultValue = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        string hint = defaultValue ? "Y/n" : "y/N";

        while (true)
        {
            System.Console.Write($"{prompt} ({hint}): ");
            string? input = System.Console.ReadLine();

            if (string.IsNullOrWhiteSpace(input))
                return defaultValue;

            string trimmed = input.Trim();
            if (trimmed.Equals("y", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (trimmed.Equals("n", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            ShowError("Invalid input. Enter 'y' or 'n', or press Enter for default.");
        }
    }

    public int PromptForInteger(string prompt, int min, int max, int? defaultValue = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);

        string rangeText = defaultValue.HasValue
            ? string.Create(CultureInfo.InvariantCulture, $"{min:N0}-{max:N0}, default: {defaultValue.Value:N0}")
            : string.Create(CultureInfo.InvariantCulture, $"{min:N0}-{max:N0}");

        while (true)
        {
            System.Console.Write($"{prompt} ({rangeText}): ");
            string? input = System.Console.ReadLine();

            if (defaultValue.HasValue && string.IsNullOrWhiteSpace(input))
                return defaultValue.Value;

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value >= min &&
                value <= max)
            {
                return value;
            }

            ShowError(string.Create(CultureInfo.InvariantCulture, $"Invalid input. Enter an integer between {min:N0} and {max:N0}."));
        }
    }

    public double PromptForDouble(string prompt, double min, double max, double? defaultValue = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);

        string rangeText = defaultValue.HasValue
            ? string.Create(CultureInfo.InvariantCulture, $"{min:F2}-{max:F2}, default: {defaultValue.Value:F2}")
            : string.Create(CultureInfo.InvariantCulture, $"{min:F2}-{max:F2}");

        while (true)
        {
            System.Console.Write($"{prompt} ({rangeText}): ");
            string? input = System.Console.ReadLine();

            if (defaultValue.HasValue && string.IsNullOrWhiteSpace(input))
                return defaultValue.Value;

            if (double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                double.IsFinite(value) &&
                value >= min &&
                value <= max)
            {
                return value;
            }

            ShowError(string.Create(CultureInfo.InvariantCulture, $"Invalid input. Enter a number between {min:F2} and {max:F2}."));
        }
    }

    public TEnum PromptEnum<TEnum>(string prompt, TEnum defaultValue) where TEnum : struct, Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);

        TEnum[] values = Enum.GetValues<TEnum>();
        System.Console.WriteLine($"\n{prompt} (default: {defaultValue}):");
        for (int i = 0; i < values.Length; i++)
        {
            string marker = EqualityComparer<TEnum>.Default.Equals(values[i], defaultValue) ? " [default]" : string.Empty;
            System.Console.WriteLine($"  {i + 1}. {values[i]}{marker}");
        }

        while (true)
        {
            System.Console.Write($"Select (1-{values.Length}, Enter for default): ");
            string? input = System.Console.ReadLine();

            if (string.IsNullOrWhiteSpace(input))
                return defaultValue;

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) &&
                idx >= 1 &&
                idx <= values.Length)
            {
                return values[idx - 1];
            }

            ShowError("Invalid selection.");
        }
    }

    public int SelectOption(string prompt, IReadOnlyList<string> options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentNullException.ThrowIfNull(options);

        if (options.Count == 0)
            return -1;

        for (int i = 0; i < options.Count; i++)
            System.Console.WriteLine($" {i + 1}. {options[i]}");

        System.Console.WriteLine();

        while (true)
        {
            System.Console.Write($"{prompt} (1-{options.Count}): ");
            string? input = System.Console.ReadLine();

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int selection) &&
                selection >= 1 &&
                selection <= options.Count)
            {
                return selection - 1;
            }

            ShowError("Invalid selection. Try again.");
        }
    }

    public void ExecuteWithCancellation(Action<CancellationToken> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, args) =>
        {
            args.Cancel = true;
            if (!cts.IsCancellationRequested)
                cts.Cancel();
        };

        System.Console.CancelKeyPress += handler;
        try
        {
            action(cts.Token);
        }
        finally
        {
            System.Console.CancelKeyPress -= handler;
        }
    }

    public void WaitForKey()
    {
        System.Console.WriteLine("\nPress any key to continue...");
        System.Console.ReadKey(intercept: true);
    }
}
