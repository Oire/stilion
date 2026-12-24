using AwesomeAssertions;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>What ripgrep is started with; <see cref="RipgrepSearcherTests"/> show what it makes of it.</summary>
public sealed class RipgrepArgumentsTests {
    private static IReadOnlyList<string> ForSearch(SearchQuery query, string[]? excludes = null, bool ignoreCase = false) =>
        RipgrepArguments.ForSearch(query, new(query.Include, ignoreCase), excludes ?? [], ignoreCase);

    [Fact]
    public void SearchesForPlainTextWithoutCaseByDefault() => ForSearch(new("red")).Should().Equal(
        "--no-config", "--json", "--crlf", "--hidden", "--fixed-strings", "--ignore-case", "--glob", "!.git", "--", "red", "."
    );

    [Fact]
    public void GivesEveryOption() {
        SearchQuery query = new("r.d") {
            IsRegularExpression = true,
            MatchCase = true,
            WholeWord = true,
            Include = ["*.cs", "src/*.txt"],
            Exclude = ["*.g.cs"],
        };

        ForSearch(query, ["**/bin"]).Should().Equal(
            "--no-config", "--json", "--crlf", "--hidden", "--case-sensitive", "--word-regexp",
            "--type-add", "stilion:*.cs", "--type-add", "stilion:*.txt", "--type", "stilion",
            "--glob", "!**/bin", "--glob", "!*.g.cs", "--glob", "!.git", "--", "r.d", "."
        );
    }

    [Fact]
    public void IgnoresTheCaseOfNamesWhereTheFileSystemDoes() {
        var arguments = ForSearch(new("red") { Include = ["*.c1"] }, ["CVS"], ignoreCase: true);

        arguments.Should().ContainInConsecutiveOrder("--type-add", "stilion:*.[cC]1");
        arguments.Should().ContainInConsecutiveOrder("--iglob", "!CVS", "--iglob", "!.git");
    }

    [Fact]
    public void KeepsAQueryInOneArgumentAfterTheOptions() =>
        ForSearch(new("--files \"a b\"")).Should().EndWith(["--", "--files \"a b\"", "."]);

    [Fact]
    public void LeavesOutBlankPatterns() =>
        ForSearch(new("red") { Include = ["", " "], Exclude = [" "] }, [""]).Should().Equal(ForSearch(new("red")));

    [Fact]
    public void RefusesAnEmptyQuery() {
        var build = () => ForSearch(new(""));

        build.Should().Throw<ArgumentException>();
    }
}
