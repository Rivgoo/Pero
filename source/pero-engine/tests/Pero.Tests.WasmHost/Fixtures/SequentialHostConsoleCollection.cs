namespace Pero.Tests.WasmHost.Fixtures;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SequentialHostConsoleCollection
{
    public const string Name = "SequentialHostConsole";
}
