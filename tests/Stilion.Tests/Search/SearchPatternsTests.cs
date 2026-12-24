using AwesomeAssertions;
using Oire.Stilion.Search;

namespace Oire.Stilion.Tests.Search;

/// <summary>The file patterns typed in the search page's fields, taken apart at their commas.</summary>
public sealed class SearchPatternsTests {
    [Theory]
    [InlineData("", "")]
    [InlineData(" , ,", "")]
    [InlineData("*.cs", "*.cs")]
    [InlineData(" *.cs ,src/** ", "*.cs|src/**")]
    [InlineData("*.{cs,ts},docs/", "*.{cs,ts}|docs/")]
    [InlineData("{a,{b,c}},d", "{a,{b,c}}|d")]
    // ripgrep then says what is wrong with it.
    [InlineData("*.{cs,ts", "*.{cs,ts")]
    [InlineData("a},b", "a}|b")]
    [InlineData(@"src\App\*.cs, docs\", "src/App/*.cs|docs/")]
    public void TakesTheTextApart(string text, string expected) =>
        String.Join('|', SearchPatterns.Read(text, hasWindowsPaths: true)).Should().Be(expected);

    // There, a name may have a backslash in it, which a pattern escapes.
    [Fact]
    public void KeepsABackslashElsewhere() =>
        SearchPatterns.Read(@"a\*b", hasWindowsPaths: false).Should().Equal(@"a\*b");
}
