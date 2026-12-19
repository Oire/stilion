using AwesomeAssertions;
using Oire.Punctum.Coloring;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

public sealed class ThemeColorsTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    [Theory]
    // Light+ writes comments #008000, strings #A31515, control keywords #AF00DB and storage #0000FF;
    // a COLORREF holds them as 0x00BBGGRR.
    [InlineData("comment.block.cs", 0x008000)]
    [InlineData("string.quoted.double.cs", 0x1515A3)]
    [InlineData("keyword.control.flow.return.cs", 0xDB00AF)]
    [InlineData("storage.type.class.cs", 0xFF0000)]
    public void ColorsScopesAsLightPlusDoes(string scope, int color) =>
        LightPlus.GetColor(["source.cs", scope]).Should().Be(color);

    // TextMateSharp matches a bare keyword, or keyword.other, with an empty rule first and keyword's
    // own after it; Nim's proc is keyword.other, with no language after it.
    [Theory]
    [InlineData("keyword")]
    [InlineData("keyword.other")]
    public void TakesTheColorOfALessSpecificRuleWhenTheFirstHasNone(string scope) =>
        LightPlus.GetColor(["source.nim", scope]).Should().Be(0xFF0000);

    [Theory]
    // Dark+ writes comments #6A9955 and strings #CE9178.
    [InlineData("comment.block.cs", 0x55996A)]
    [InlineData("string.quoted.double.cs", 0x7891CE)]
    public void ColorsScopesAsDarkPlusDoes(string scope, int color) =>
        DarkPlus.GetColor(["source.cs", scope]).Should().Be(color);

    [Fact]
    public void GivesUnmatchedScopesTheDefaultForeground() {
        LightPlus.GetColor(["source.cs"]).Should().Be(LightPlus.DefaultForeground);
        DarkPlus.GetColor(["source.cs", "punctuation.terminator.statement.cs"]).Should().Be(DarkPlus.DefaultForeground);
        DarkPlus.GetColor([]).Should().Be(DarkPlus.DefaultForeground);
    }

    [Fact]
    public void TheInnermostColoredScopeWins() {
        // A comment inside a string-colored scope is a comment; an uncolored scope inside a comment
        // stays a comment.
        LightPlus.GetColor(["source.cs", "string.quoted.double.cs", "comment.line.cs"]).Should().Be(0x008000);
        LightPlus.GetColor(["source.cs", "comment.block.cs", "meta.something.cs"]).Should().Be(0x008000);
    }

    [Fact]
    public void AppliesRulesThatNameParentScopes() {
        // Light+ has "source.cpp keyword.operator.new" in #AF00DB; outside C++, keyword.operator.new
        // is a plain keyword.
        var inCpp = LightPlus.GetColor(["source.cpp", "keyword.operator.new.cpp"]);
        var inCSharp = LightPlus.GetColor(["source.cs", "keyword.operator.new.cs"]);

        inCpp.Should().Be(0xDB00AF);
        inCSharp.Should().NotBe(0xDB00AF);
    }

    // The cache must tell scopes apart by all of them, not by the innermost alone: the same
    // innermost scope under different parents has different colors, asked in either order.
    [Fact]
    public void CachesColorsByAllTheScopes() {
        ThemeColors cppFirst = Catalog.LoadTheme(ThemeName.LightPlus);
        ThemeColors csharpFirst = Catalog.LoadTheme(ThemeName.LightPlus);
        List<string> inCpp = ["source.cpp", "keyword.operator.new"];
        List<string> inCSharp = ["source.cs", "keyword.operator.new"];

        var cpp = cppFirst.GetColor(inCpp);
        var csharp = cppFirst.GetColor(inCSharp);
        csharpFirst.GetColor(inCSharp).Should().Be(csharp);
        csharpFirst.GetColor(inCpp).Should().Be(cpp);

        cpp.Should().Be(0xDB00AF);
        csharp.Should().NotBe(cpp);
        cppFirst.GetColor(inCpp).Should().Be(cpp, "asked again, from the cache");
        cppFirst.GetColor(inCSharp).Should().Be(csharp, "asked again, from the cache");
    }

    [Fact]
    public void RejectsNullScopes() {
        var act = () => LightPlus.GetColor(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("#123456", 0x563412)]
    [InlineData("#abcdef", 0xEFCDAB)]
    [InlineData("#ABC", 0xCCBBAA)]
    [InlineData("#ABC8", 0xCCBBAA)]
    [InlineData("#11223344", 0x332211)]
    [InlineData("#FFFFFF80", 0xFFFFFF)]
    public void ParsesThemeColorsIntoColorRefs(string value, int colorRef) {
        ThemeColors.TryParseColor(value, out var parsed).Should().BeTrue();

        parsed.Should().Be(colorRef);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("123456")]
    [InlineData("#+12345")]
    public void RejectsWhatIsNotAColor(string? value) {
        ThemeColors.TryParseColor(value, out var parsed).Should().BeFalse();

        parsed.Should().Be(0);
    }

    [Fact]
    public void RejectsANullTheme() {
        var act = () => new ThemeColors(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
