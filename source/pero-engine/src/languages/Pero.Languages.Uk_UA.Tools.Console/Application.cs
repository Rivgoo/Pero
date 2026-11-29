using Pero.Core.Observability;
using Pero.Languages.Uk_UA.Tools.Console.Commands;
using Pero.Languages.Uk_UA.Tools.Console.Logging;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Languages.Uk_UA.Tools.Console.UI;
using Pero.Tools.Compiler.Services;

namespace Pero.Languages.Uk_UA.Tools.Console;

public sealed class Application
{
    private static readonly IReadOnlyList<string> _menuOptions =
    [
        "Compile raw text dictionary to binary Format v2 (.perodic)",
        "Build N-gram model from corpus Format v2 (.perongram)",
        "Load binary dictionary and analyze words",
        "Measure dictionary memory usage",
        "Run dictionary performance stress test",
        "Analyze N-gram model stats & lookup",
        "Generate Automated Spell-Check Tests (JSON)",
        "Exit"
    ];

    private readonly ConsoleInterface _ui;
    private readonly CompileCommand _compileCommand;
    private readonly AnalyzeCommand _analyzeCommand;
    private readonly MemoryUsageCommand _memoryUsageCommand;
    private readonly StressTestCommand _stressTestCommand;
    private readonly BuildNgramsCommand _buildNgramsCommand;
    private readonly AnalyzeNgramCommand _analyzeNgramCommand;
    private readonly GenerateTestsCommand _generateTestsCommand;

    public Application()
    {
        _ui = new ConsoleInterface();
        string currentDirectory = Directory.GetCurrentDirectory();
        var fileLocator = new FileLocator(currentDirectory);
        var logger = new ConsolePeroLogger(PeroLogLevel.Warning);

        var tagParser = new UkMorphologyCompilerPlugin();
        var dictParser = new FstSuffixDictionaryParser(tagParser);
        var fstSerializer = new FstSerializer();
        var compilerFacade = new FstSuffixDictionaryCompilerFacade(dictParser, fstSerializer);

        var ngramCounter = new NgramCounter();
        var ngramCompressor = new NgramCompressor();
        var builderFacade = new NgramBuilderFacade(ngramCounter, ngramCompressor, logger);

        _compileCommand = new CompileCommand(_ui, fileLocator, compilerFacade);
        _buildNgramsCommand = new BuildNgramsCommand(_ui, fileLocator, builderFacade);
        _analyzeCommand = new AnalyzeCommand(_ui, fileLocator);
        _memoryUsageCommand = new MemoryUsageCommand(_ui, fileLocator);
        _stressTestCommand = new StressTestCommand(_ui, fileLocator);
        _analyzeNgramCommand = new AnalyzeNgramCommand(_ui, fileLocator);
        _generateTestsCommand = new GenerateTestsCommand(_ui, fileLocator);
    }

    public void Run()
    {
        while (true)
        {
            _ui.ShowHeader("Pero Dictionary & N-gram Tools (Format v2)");

            int selection = _ui.SelectOption("Choose an action", _menuOptions);

            switch (selection)
            {
                case 0:
                    _compileCommand.Execute();
                    break;
                case 1:
                    _buildNgramsCommand.Execute();
                    break;
                case 2:
                    _analyzeCommand.Execute();
                    break;
                case 3:
                    _memoryUsageCommand.Execute();
                    break;
                case 4:
                    _stressTestCommand.Execute();
                    break;
                case 5:
                    _analyzeNgramCommand.Execute();
                    break;
                case 6:
                    _generateTestsCommand.Execute();
                    break;
                case 7:
                    _ui.ShowMessage("Exiting...");
                    return;
            }
        }
    }
}
