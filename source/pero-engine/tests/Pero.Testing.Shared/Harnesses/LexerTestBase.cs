using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Data.Tokenization;

namespace Pero.Testing.Shared.Harnesses;

/// <summary>
/// Shared test harness validating <see cref="ILexer"/> tokenization over raw prose fragments.
/// </summary>
public abstract class LexerTestBase
{
    protected abstract ILexer CreateLexer();

    protected void VerifyLexing(TokenizerTestCase testCase, string fileName)
    {
        ArgumentNullException.ThrowIfNull(testCase);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        ILexer lexer = CreateLexer();
        var fragment = new TextFragment(
            testCase.Input,
            FragmentKind.Prose,
            new TextSpan(0, testCase.Input.Length));

        IReadOnlyList<Token> actual = lexer.Tokenize([fragment]);
        TokenVerifier.Verify(testCase.Input, actual, testCase.Expected, $"{fileName} | {testCase.Name}");
    }
}
