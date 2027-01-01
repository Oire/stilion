using AwesomeAssertions;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>What ripgrep is told of the included files, and which of those it finds are kept.</summary>
public sealed class SearchIncludesTests {
    [Theory]
    [InlineData("*.cs", "*.cs")]
    [InlineData(" *.cs ", "*.cs")]
    [InlineData("*.{cs,ts}", "*.{cs,ts}")]
    [InlineData("src/**/*.cs", "*.cs")]
    [InlineData("src/", "**")]
    [InlineData("src/**", "**")]
    [InlineData("{src/a,b}.cs", "*")]
    [InlineData("[a-c]*.cs", "?*.cs")]
    [InlineData("[]a].cs", "?.cs")]
    [InlineData("a:b.cs", "a?b.cs")]
    [InlineData(@"\[a].cs", "?a].cs")]
    // Left as they were typed, for ripgrep to say what's wrong.
    [InlineData("a[b.cs", "a[b.cs")]
    [InlineData("a[!", "a[!")]
    [InlineData("a{b.cs", "a{b.cs")]
    [InlineData("ab}.cs", "ab}.cs")]
    [InlineData("[z-a].cs", "[z-a].cs")]
    [InlineData(" src/[!9-0]*.cs", "src/[!9-0]*.cs")]
    [InlineData("[z-a]/b.cs", "[z-a]/b.cs")]
    [InlineData("[z-a]/", "[z-a]/")]
    public void GivesRipgrepAGlobForTheName(string pattern, string expected) =>
        new SearchIncludes([pattern], ignoreCase: false).NameGlobs.Should().Equal(expected);

    [Fact]
    public void SpellsOutBothCasesForRipgrep() {
        new SearchIncludes(["é_1.{c,D}"], ignoreCase: true).NameGlobs.Should().Equal("[éÉ]_1.{[cC],[dD]}");
        new SearchIncludes(["a[b.cs"], ignoreCase: true).NameGlobs.Should().Equal("a[b.cs");
        new SearchIncludes(["a{b.cs"], ignoreCase: true).NameGlobs.Should().Equal("a{b.cs");
    }

    [Theory]
    [InlineData("src/*.cs", "src/a.cs", true)]
    [InlineData("src/*.cs", "src/deep/a.cs", false)]
    [InlineData("src/*.cs", "a.cs", false)]
    [InlineData("/*.cs", "a.cs", true)]
    [InlineData("/*.cs", "src/a.cs", false)]
    [InlineData("src/**/*.cs", "src/deep/er/a.cs", true)]
    [InlineData("**/src/*.cs", "src/a.cs", true)]
    [InlineData("src/", "lib/src/deep/a.cs", true)]
    [InlineData("src/", "lib/a.cs", false)]
    [InlineData("lib/src/", "lib/src/a.cs", true)]
    [InlineData("lib/src/", "src/a.cs", false)]
    [InlineData("{src,lib/x}/*.cs", "lib/x/a.cs", true)]
    [InlineData("[ab].cs", "src/b.cs", true)]
    [InlineData("[ab].cs", "c.cs", false)]
    [InlineData("[_a].cs", "_.cs", true)]
    public void KeepsTheFilesOfThePattern(string pattern, string path, bool isKept) =>
        new SearchIncludes([pattern], ignoreCase: false)
            .Matches(path.Replace('/', Path.DirectorySeparatorChar))
            .Should().Be(isKept);

    [Fact]
    public void KeepsAFileAnyPatternTakes() {
        SearchIncludes includes = new(["src/*.cs", "*.txt"], ignoreCase: false);

        includes.Matches("a.txt").Should().BeTrue();
        includes.Matches("a.cs").Should().BeFalse();
    }

    [Fact]
    public void TakesLetterCaseAsTheFileSystemDoes() {
        var path = Path.Combine("SRC", "A.CS");

        new SearchIncludes(["src/*.cs"], ignoreCase: true).Matches(path).Should().BeTrue();
        new SearchIncludes(["src/*.cs"], ignoreCase: false).Matches(path).Should().BeFalse();
    }

    [Fact]
    public void KeepsEveryFileWithNoPattern() {
        SearchIncludes includes = new([" "], ignoreCase: false);

        includes.NameGlobs.Should().BeEmpty();
        includes.Matches("a.cs").Should().BeTrue();
    }
}
