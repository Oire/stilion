using System.Text;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// TextMateSharp 3 against what Punctum colored with before: every bundled grammar loads and
/// tokenizes, which pins GregsEx's compatibility (sebastienros/gregsex#56: a TextMateSharp built
/// against one GregsEx can throw <see cref="MissingMethodException"/> with another), and the sample
/// sources tokenize exactly as TextMateSharp 2.0.5 with Oniguruma tokenized them.
/// </summary>
/// <remarks>
/// The expected tokens are in <c>Coloring/Tokens</c>, one file per sample language, written with
/// TextMateSharp 2.0.5 by tokenizing each sample block line by line as <see cref="LineTokenizer"/>
/// does: one line a token, <c>line:start-end</c> and its scopes, lines counted from 1.
/// </remarks>
public sealed class TokenizerCompatibilityTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly TimeSpan LineTimeLimit = TimeSpan.FromSeconds(10);

    // The language travels by name: SampleLanguage is internal, and a test method is public.
    public static TheoryData<string> Languages => [.. SampleSources.Languages.Select(language => language.ToString())];

    /// <summary>
    /// Each bundled language's first extension, the way <see cref="GrammarCatalog.FindGrammar"/> is
    /// asked for its grammar.
    /// </summary>
    public static TheoryData<string> BundledExtensions => [
        .. new RegistryOptions(ThemeName.LightPlus).GetAvailableLanguages()
            .Where(language => language.Extensions is [_, ..])
            .Select(language => language.Extensions[0])
            .Where(extension => extension.Length > 1 && extension[0] == '.')
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal),
    ];

    [Fact]
    public void BundlesTheLanguagesTheSamplesAreIn() =>
        BundledExtensions.Select(row => row.Data)
            .Should().Contain(SampleSources.Languages.Select(SampleSources.GetExtension));

    [Theory]
    [MemberData(nameof(BundledExtensions))]
    public void EveryBundledGrammarLoadsAndTokenizes(string extension) {
        var grammar = Catalog.FindGrammar(extension);

        grammar.Should().NotBeNull($"a bundled language takes {extension}");
        var result = grammar!.TokenizeLine("x = \"a\" + 1; // b", null, LineTimeLimit);
        result.Tokens.Should().NotBeEmpty();
        result.Tokens[^1].EndIndex.Should().BeGreaterThan(0);
        result.RuleStack.Should().NotBeNull();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void TokensAreTheSameAsTextMateSharp205s(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var expected = ReadExpected(language);

        var actual = Tokenize(language);

        var differing = Enumerable.Range(0, Math.Max(expected.Count, actual.Count))
            .Where(line => !LineAt(expected, line).SequenceEqual(LineAt(actual, line), StringComparer.Ordinal))
            .Take(3)
            .Select(line =>
                $"line {line + 1}:\n  2.0.5: {String.Join("\n         ", LineAt(expected, line))}"
                    + $"\n  now:   {String.Join("\n         ", LineAt(actual, line))}"
            );
        differing.Should().BeEmpty($"the {language} sample tokenizes as it did with TextMateSharp 2.0.5");
        actual.Should().HaveCount(SampleSources.GetBlockLines(language).Length);
    }

    /// <summary>The tokens of each line of <paramref name="language"/>'s sample block, as the expected files hold them.</summary>
    private static List<List<string>> Tokenize(SampleLanguage language) {
        var grammar = Catalog.FindGrammar(SampleSources.GetExtension(language))!;
        var lines = SampleSources.GetBlockLines(language);
        var text = String.Join('\n', lines);
        List<List<string>> tokens = [];
        IStateStack? state = null;
        var start = 0;
        for (var line = 0; line < lines.Length; line++) {
            // A slice of the whole text, as LineTokenizer passes it.
            var result = grammar.TokenizeLine(text.AsMemory(start, lines[line].Length), state, LineTimeLimit);
            state = result.RuleStack;
            tokens.Add([
                .. result.Tokens.Select(token =>
                    $"{line + 1}:{token.StartIndex}-{token.EndIndex} {String.Join(' ', token.Scopes)}"
                ),
            ]);
            start += lines[line].Length + 1;
        }

        return tokens;
    }

    /// <summary>The expected tokens of <paramref name="language"/>, grouped by line.</summary>
    private static List<List<string>> ReadExpected(SampleLanguage language) {
        using var stream = typeof(TokenizerCompatibilityTests).Assembly
            .GetManifestResourceStream($"Tokens.{language}.txt")
            ?? throw new InvalidOperationException($"The expected tokens of {language} aren't embedded.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        List<List<string>> tokens = [];
        while (reader.ReadLine() is { } entry) {
            var line = Int32.Parse(entry.AsSpan(0, entry.IndexOf(':', StringComparison.Ordinal)), provider: null);
            while (tokens.Count < line) {
                tokens.Add([]);
            }

            tokens[line - 1].Add(entry);
        }

        return tokens;
    }

    private static List<string> LineAt(List<List<string>> tokens, int line) => line < tokens.Count ? tokens[line] : [];
}
