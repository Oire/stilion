using AwesomeAssertions;
using Oire.Punctum.Coloring;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

public sealed class GrammarCatalogTests {
    private static readonly GrammarCatalog Catalog = new();

    [Theory]
    [InlineData(".cs", "source.cs")]
    [InlineData(".php", "text.html.php")]
    [InlineData(".cpp", "source.cpp")]
    [InlineData(".h", "source.cpp")]
    [InlineData(".hpp", "source.cpp")]
    [InlineData(".js", "source.js")]
    public void FindsTheGrammarForEachSupportedExtension(string extension, string scope) {
        Catalog.FindScope(extension).Should().Be(scope);

        var grammar = Catalog.FindGrammar(extension);

        grammar.Should().NotBeNull();
        grammar!.GetScopeName().Should().Be(scope);
    }

    [Fact]
    public void IgnoresTheExtensionsCase() => Catalog.FindScope(".CS").Should().Be("source.cs");

    [Theory]
    [InlineData(".xyz")]
    [InlineData(".kt")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("cs")]
    public void FindsNothingForAnUnknownExtension(string extension) {
        Catalog.FindScope(extension).Should().BeNull();
        Catalog.FindGrammar(extension).Should().BeNull();
    }

    [Fact]
    public void RejectsANullExtension() {
        var act = () => Catalog.FindScope(null!);
        var name = () => Catalog.FindLanguageName(null!);

        act.Should().Throw<ArgumentNullException>();
        name.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(".cs", "C#")]
    [InlineData(".CS", "C#")]
    [InlineData(".php", "PHP")]
    [InlineData(".cpp", "C++")]
    [InlineData(".js", "JavaScript")]
    public void NamesTheLanguageAsVsCodeDoes(string extension, string name) =>
        Catalog.FindLanguageName(extension).Should().Be(name);

    [Theory]
    [InlineData(".xyz")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("cs")]
    public void NamesNoLanguageForAnUnknownExtension(string extension) =>
        Catalog.FindLanguageName(extension).Should().BeNull();

    [Fact]
    public void PhpFilesStartInHtml() {
        // A PHP file is HTML until <?php; the grammar has to color both.
        var grammar = Catalog.FindGrammar(".php")!;

        var html = grammar.TokenizeLine("<p>hi</p>", null, TimeSpan.FromSeconds(10));
        var php = grammar.TokenizeLine("<?php echo 1;", html.RuleStack, TimeSpan.FromSeconds(10));

        html.Tokens.SelectMany(token => token.Scopes)
            .Should().Contain(scope => scope.StartsWith("entity.name.tag", StringComparison.Ordinal));
        php.Tokens.SelectMany(token => token.Scopes).Should().Contain("source.php");
    }

    [Theory]
    [InlineData(ThemeName.LightPlus, 0x000000, 0xFFFFFF)]
    // Dark+ writes #D4D4D4 on #1E1E1E.
    [InlineData(ThemeName.DarkPlus, 0xD4D4D4, 0x1E1E1E)]
    public void LoadsTheLightPlusAndDarkPlusThemes(ThemeName name, int foreground, int background) {
        var colors = Catalog.LoadTheme(name);

        colors.DefaultForeground.Should().Be(foreground);
        colors.DefaultBackground.Should().Be(background);
    }
}
