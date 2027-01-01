using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>What ripgrep is started with; <see cref="RipgrepSearcherTests"/> show what it makes of it.</summary>
public sealed class RipgrepArgumentsTests {
    private static IReadOnlyList<string> ForSearch(SearchQuery query, string[]? excludes = null, bool ignoreCase = false) =>
        RipgrepArguments.ForSearch(query, new(query.Include, ignoreCase), excludes ?? [], ignoreCase, isInRepository: true);

    [Fact]
    public void SearchesForPlainTextWithoutCaseByDefault() => ForSearch(new("red")).Should().Equal(
        "--json", "--crlf", "--max-filesize", $"{FileLimit.MaximumMegabytes}M", "--no-config", "--hidden", "--glob", "!.git", "--fixed-strings", "--ignore-case", "--", "red", "."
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
            "--json", "--crlf", "--max-filesize", $"{FileLimit.MaximumMegabytes}M", "--no-config", "--hidden", "--glob", "!**/bin", "--glob", "!*.g.cs", "--glob", "!.git",
            "--case-sensitive", "--word-regexp",
            "--type-add", "stilion:*.cs", "--type-add", "stilion:*.txt", "--type", "stilion", "--", "r.d", "."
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
    public void ListsTheFilesOfTheSameScope() {
        RipgrepArguments.ForFiles(["**/bin", " "], ignoreCase: false, isInRepository: true).Should().Equal(
            "--files", "--null", "--no-config", "--hidden", "--glob", "!**/bin", "--glob", "!.git", "."
        );
        RipgrepArguments.ForFiles(["bin"], ignoreCase: true, isInRepository: true)
            .Should().ContainInConsecutiveOrder("--iglob", "!bin", "--iglob", "!.git");
    }

    [Fact]
    public void FollowsGitignoreOutsideARepositoryToo() {
        string[] expected = ["--no-require-git", "--no-ignore-parent", "--no-ignore-global"];
        SearchQuery query = new("red");

        RipgrepArguments.ForSearch(query, new([], false), [], false, isInRepository: false).Should().ContainInConsecutiveOrder(expected);
        RipgrepArguments.ForFiles([], false, isInRepository: false).Should().ContainInConsecutiveOrder(expected);
        ForSearch(query).Should().NotIntersectWith(expected);
    }

    [Fact]
    public void KnowsWhichExcludeWasRefused() {
        const string reason = "error parsing glob '!a[b': unclosed character class; missing ']'";

        RipgrepArguments.IsRefusedExclude("a[b", reason).Should().BeTrue();
        RipgrepArguments.IsRefusedExclude(" a[b ", reason).Should().BeTrue();
        RipgrepArguments.IsRefusedExclude("a[", reason).Should().BeFalse();
        // An include is named without the "!".
        RipgrepArguments.IsRefusedExclude("a[b", reason.Replace("!", "")).Should().BeFalse();
        RipgrepArguments.IsRefusedExclude("a[b", "unclosed group").Should().BeFalse();
    }

    [Fact]
    public void RefusesAnEmptyQuery() {
        var build = () => ForSearch(new(""));

        build.Should().Throw<ArgumentException>();
    }
}
