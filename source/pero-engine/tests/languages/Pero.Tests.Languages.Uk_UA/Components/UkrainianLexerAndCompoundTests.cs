using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Engine.Lexing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Data.Tokenization;
using Pero.Testing.Shared.Harnesses;
using Pero.Testing.Shared.Loaders;
using Pero.Tests.Languages.Uk_UA.Fixtures;

namespace Pero.Tests.Languages.Uk_UA.Components;

[Collection(UkrainianEngineCollection.Name)]
public sealed class UkrainianLexerAndCompoundTests(UkrainianEngineFixture fixture) : LexerTestBase
{
    public static TheoryData<TokenizerTestCase, string> LexerCases
    {
        get
        {
            var data = new TheoryData<TokenizerTestCase, string>();
            foreach ((TokenizerTestSuite suite, string fileName) in JsonLoader.Load<TokenizerTestSuite>("TestCases/uk-UA/Tokenization"))
            {
                foreach (TokenizerTestCase testCase in suite.Cases)
                    data.Add(testCase, fileName);
            }

            return data;
        }
    }

    protected override ILexer CreateLexer() => new UkrainianLexer();

    [Theory]
    [MemberData(nameof(LexerCases))]
    public void Tokenize_UkrainianSpecificRules_ProducesExpectedTokensAndTraits(TokenizerTestCase testCase, string fileName) =>
        VerifyLexing(testCase, fileName);

    [Theory]
    [InlineData("Він говорить по-українськи.", "по-українськи")]
    [InlineData("Це був будь-який варіант.", "будь-який")]
    [InlineData("Вони зустрілися віч-на-віч.", "віч-на-віч")]
    [InlineData("Це р-н центральний.", "р-н")]
    [InlineData("Швидкість 20 м/с або 72 км/год.", "км/год")]
    [InlineData("Видавництво вид-во випустило книгу.", "вид-во")]
    public void FullPipeline_CompoundResolver_MergesHyphenatedAndSlashedCompounds(string input, string expectedCompoundToken)
    {
        InspectionReport inspected = fixture.Engine.Inspect(new InspectionCommand(input, LanguageCode.UkUa)).AssertSuccess();

        List<Token> words = inspected.Paragraphs
            .SelectMany(static p => p.Sentences)
            .SelectMany(static s => s.Tokens)
            .Where(static t => t.Kind == TokenKind.Word)
            .ToList();

        words.Select(static w => w.NormalizedText).Should().Contain(expectedCompoundToken);
        Token merged = words.First(w => w.NormalizedText == expectedCompoundToken);

        if (expectedCompoundToken.Contains('-'))
            merged.HasTrait(TokenTraits.ContainsHyphen).Should().BeTrue();
    }
}
