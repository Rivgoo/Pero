using System.Text;
using Pero.Testing.Shared.Data;

namespace Pero.Testing.Shared.Loaders;

/// <summary>
/// Loads .ptf (Pero Test Format) files designed for exact String-to-String transformation testing.
/// Supports implicit RAW mode for readable text and explicit HEX mode for precise byte control.
/// </summary>
public static class PtfLoader
{
    private const string HeaderPrefix = "=== TEST:";
    private const string ModePrefix = "MODE:";
    private const string InputMarker = "[INPUT]";
    private const string ExpectedMarker = "[EXPECTED]";
    private const string EndMarker = "[END]";
    private const string CommentPrefix = "COMMENT:";

    /// <summary>
    /// Scans a directory for .ptf files and yields test cases compatible with xUnit [MemberData].
    /// </summary>
    /// <param name="relativePath">Path relative to the test assembly output directory.</param>
    /// <returns>An enumeration of object arrays: [InputText, ExpectedText, TestCaseName]</returns>
    public static IEnumerable<object[]> Load(string relativePath)
    {
        string directory = ResolveDirectory(relativePath);
        string[] files = Directory.GetFiles(directory, "*.ptf", SearchOption.AllDirectories);

        if (files.Length == 0)
            throw new FileNotFoundException($"No .ptf files found in directory: {directory}");

        foreach (string file in files)
        {
            foreach (TextTransformationTestCase testCase in ParseFile(file))
                yield return [testCase.Input, testCase.Expected, testCase.Name];
        }
    }

    /// <summary>
    /// Parses a single .ptf file into a sequence of TextTransformationTestCase objects.
    /// Uses a strict state machine to ensure file format integrity.
    /// </summary>
    private static IEnumerable<TextTransformationTestCase> ParseFile(string filePath)
    {
        string[] lines = File.ReadAllLines(filePath);
        var currentCase = new TextTransformationTestCase();
        var buffer = new StringBuilder();

        string state = "IDLE";
        string mode = "RAW";
        string fileName = Path.GetFileName(filePath);

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            string trimmed = line.Trim();
            int lineNumber = i + 1;

            if (state == "IDLE")
            {
                if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith(CommentPrefix, StringComparison.Ordinal))
                    continue;
            }

            if (line.StartsWith(HeaderPrefix, StringComparison.Ordinal))
            {
                if (state != "IDLE")
                {
                    throw new InvalidDataException(
                        $"File '{fileName}', Line {lineNumber}: Unexpected '{HeaderPrefix}'. " +
                        $"Previous test '{currentCase.Name}' was not closed with '{EndMarker}'.");
                }

                currentCase = new TextTransformationTestCase
                {
                    Name = line[HeaderPrefix.Length..].Trim(),
                    LineNumber = lineNumber
                };
                mode = "RAW";
                continue;
            }

            if (line.StartsWith(ModePrefix, StringComparison.Ordinal))
            {
                if (string.IsNullOrEmpty(currentCase.Name))
                {
                    throw new InvalidDataException(
                        $"File '{fileName}', Line {lineNumber}: '{ModePrefix}' found outside of a test block.");
                }

                mode = line[ModePrefix.Length..].Trim().ToUpperInvariant();

                if (mode != "RAW" && mode != "HEX")
                {
                    throw new InvalidDataException(
                        $"File '{fileName}', Line {lineNumber}: Unknown mode '{mode}'. Supported modes are RAW and HEX.");
                }
                continue;
            }

            if (trimmed == InputMarker)
            {
                if (string.IsNullOrEmpty(currentCase.Name))
                    throw new InvalidDataException($"File '{fileName}', Line {lineNumber}: '{InputMarker}' found before a test header.");

                state = "INPUT";
                buffer.Clear();
                continue;
            }

            if (trimmed == ExpectedMarker)
            {
                if (state != "INPUT")
                {
                    throw new InvalidDataException(
                        $"File '{fileName}', Line {lineNumber}: Unexpected '{ExpectedMarker}'. Expected state was 'INPUT', but current state is '{state}'.");
                }

                currentCase.Input = ProcessBuffer(buffer, mode, fileName, lineNumber);
                state = "EXPECTED";
                buffer.Clear();
                continue;
            }

            if (trimmed == EndMarker)
            {
                if (state != "EXPECTED")
                {
                    throw new InvalidDataException(
                        $"File '{fileName}', Line {lineNumber}: Unexpected '{EndMarker}'. Expected state was 'EXPECTED', but current state is '{state}'.");
                }

                currentCase.Expected = ProcessBuffer(buffer, mode, fileName, lineNumber);
                yield return currentCase;

                state = "IDLE";
                currentCase = new TextTransformationTestCase();
                continue;
            }

            if (state is "INPUT" or "EXPECTED")
            {
                if (trimmed.StartsWith(CommentPrefix, StringComparison.Ordinal))
                    continue;

                if (mode == "RAW")
                    buffer.AppendLine(line);
                else
                    buffer.Append(line);
            }
        }

        if (state != "IDLE")
        {
            throw new InvalidDataException(
                $"File '{fileName}': Unexpected end of file. Test '{currentCase.Name}' (started at line {currentCase.LineNumber}) was never closed with '{EndMarker}'.");
        }
    }

    /// <summary>
    /// Converts the accumulated buffer into the final string based on the active mode.
    /// </summary>
    private static string ProcessBuffer(StringBuilder buffer, string mode, string fileName, int currentLine)
    {
        if (mode == "RAW")
        {
            string rawText = buffer.ToString();

            if (rawText.EndsWith(Environment.NewLine, StringComparison.Ordinal))
                return rawText[..^Environment.NewLine.Length];

            if (rawText.EndsWith('\n'))
                return rawText[..^1];

            return rawText;
        }

        if (mode == "HEX")
        {
            string hexString = buffer.ToString()
                .Replace(" ", string.Empty, StringComparison.Ordinal)
                .Replace("\t", string.Empty, StringComparison.Ordinal)
                .Replace("\r", string.Empty, StringComparison.Ordinal)
                .Replace("\n", string.Empty, StringComparison.Ordinal);

            if (string.IsNullOrEmpty(hexString))
                return string.Empty;

            try
            {
                byte[] bytes = Convert.FromHexString(hexString);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (FormatException)
            {
                throw new InvalidDataException(
                    $"File '{fileName}', Line {currentLine}: Failed to parse HEX block. Ensure the block contains only valid hexadecimal characters (0-9, A-F) and spaces.");
            }
        }

        throw new InvalidOperationException($"Unsupported mode: {mode}");
    }

    /// <summary>
    /// Resolves the absolute path to the test data directory.
    /// </summary>
    private static string ResolveDirectory(string relativePath)
    {
        string baseDir = AppContext.BaseDirectory;
        string fullPath = Path.GetFullPath(Path.Combine(baseDir, relativePath));

        if (Directory.Exists(fullPath))
            return fullPath;

        string candidate = Path.GetFullPath(Path.Combine(baseDir, "../../../", relativePath));
        if (Directory.Exists(candidate))
            return candidate;

        throw new DirectoryNotFoundException($"Test data directory not found at '{fullPath}' or '{candidate}'. Check your relative path and 'CopyToOutputDirectory' settings.");
    }
}
