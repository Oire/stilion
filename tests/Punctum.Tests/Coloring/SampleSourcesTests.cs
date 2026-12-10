using AwesomeAssertions;
using Oire.Punctum.Coloring;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

public sealed class SampleSourcesTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly TimeSpan LineTimeLimit = TimeSpan.FromSeconds(10);

    // The language travels by name: SampleLanguage is internal, and a test method is public.
    public static TheoryData<string> Languages => [.. SampleSources.Languages.Select(language => language.ToString())];

    /// <summary>Each line's tokens, tokenized in order so the state carries from line to line.</summary>
    private static List<IToken[]> Tokenize(SampleLanguage language, string text) {
        var grammar = Catalog.FindGrammar(SampleSources.GetExtension(language))!;
        List<IToken[]> tokens = [];
        IStateStack? state = null;
        foreach (var line in text.Split('\n')) {
            var result = grammar.TokenizeLine(line, state, LineTimeLimit);
            tokens.Add(result.Tokens);
            state = result.RuleStack;
        }

        return tokens;
    }

    [Fact]
    public void CoversEveryLanguage() =>
        SampleSources.Languages.Should().BeEquivalentTo(
            [SampleLanguage.CSharp, SampleLanguage.Php, SampleLanguage.Cpp, SampleLanguage.JavaScript]
        );

    [Theory]
    [MemberData(nameof(Languages))]
    public void EachBlockIsAboutAHundredLines(string languageName) =>
        SampleSources.GetBlockLines(Enum.Parse<SampleLanguage>(languageName)).Length.Should().BeInRange(90, 110);

    [Theory]
    [MemberData(nameof(Languages))]
    public void HasExactlyTheLinesAskedFor(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        foreach (var lineCount in new[] { 1, 2, 50, 99, 250, 5_000 }) {
            var text = SampleSources.Build(language, lineCount);

            text.Count(character => character == '\n')
                .Should().Be(lineCount - 1, $"{lineCount} lines have {lineCount - 1} line breaks");
            text.Should().NotContain("\r");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void RepeatsTheBlock(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var block = SampleSources.GetBlockLines(language);

        var lines = SampleSources.Build(language, block.Length * 2 + 3).Split('\n');

        lines[..block.Length].Should().Equal(block);
        lines[block.Length..(block.Length * 2)].Should().Equal(block);
        lines[(block.Length * 2)..].Should().Equal(block[..3]);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void TokenizesWithoutErrors(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        // Two blocks, so the second starts in whatever state the first left.
        var text = SampleSources.Build(language, SampleSources.GetBlockLines(language).Length * 2);

        var tokens = Tokenize(language, text);

        var invalid = tokens
            .SelectMany((line, index) => line.Select(token => (Line: index + 1, token.Scopes)))
            .Where(token => token.Scopes.Any(scope => scope.StartsWith("invalid", StringComparison.Ordinal)))
            .Select(token => $"line {token.Line}: {String.Join(' ', token.Scopes)}");
        invalid.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EndsEachBlockInTheStateItStartedIn(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        // A block that left a comment or a string open would color every copy after it wrongly.
        var block = SampleSources.GetBlockLines(language).Length;
        var text = SampleSources.Build(language, block * 2);

        var tokens = Tokenize(language, text);

        for (var line = 0; line < block; line++) {
            tokens[block + line].Select(token => String.Join(' ', token.Scopes))
                .Should().Equal(
                    tokens[line].Select(token => String.Join(' ', token.Scopes)),
                    $"line {line + 1} of each block"
                );
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void HasACommentThatSpansLines(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var text = SampleSources.Build(language, SampleSources.GetBlockLines(language).Length);
        var lines = text.Split('\n');

        var tokens = Tokenize(language, text);

        // A line with no comment opener on it that is still a block comment: the state carried
        // over from the line before.
        Enumerable.Range(0, lines.Length).Should().Contain(line =>
            !lines[line].Contains("/*", StringComparison.Ordinal)
            && !String.IsNullOrWhiteSpace(lines[line])
            && tokens[line].All(token =>
                token.Scopes.Any(scope => scope.StartsWith("comment.block", StringComparison.Ordinal))
            )
        );
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void HasKeywordsStringsNumbersAndComments(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var text = SampleSources.Build(language, SampleSources.GetBlockLines(language).Length);

        var scopes = Tokenize(language, text).SelectMany(line => line).SelectMany(token => token.Scopes).ToHashSet();

        string[] wanted = [
            "keyword",
            "storage",
            "string",
            "constant.numeric",
            "comment.line",
            "comment.block",
            "comment.block.documentation",
        ];
        foreach (var kind in wanted) {
            scopes.Should().Contain(
                scope => scope.StartsWith(kind + ".", StringComparison.Ordinal),
                $"the {language} sample has {kind}"
            );
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void TheLanguageHasAGrammar(string languageName) =>
        Catalog.FindGrammar(SampleSources.GetExtension(Enum.Parse<SampleLanguage>(languageName))).Should().NotBeNull();

    [Fact]
    public void RejectsFewerThanOneLine() {
        var act = () => SampleSources.Build(SampleLanguage.CSharp, 0);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RejectsAnUnknownLanguage() {
        var build = () => SampleSources.Build((SampleLanguage)99, 10);
        var extension = () => SampleSources.GetExtension((SampleLanguage)99);

        build.Should().Throw<ArgumentOutOfRangeException>();
        extension.Should().Throw<ArgumentOutOfRangeException>();
    }
}
