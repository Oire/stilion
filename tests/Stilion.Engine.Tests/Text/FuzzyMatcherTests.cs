using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.Tests.Text;

/// <summary>What <see cref="FuzzyMatcher"/> matches, which match it puts first, and how fast.</summary>
public sealed class FuzzyMatcherTests {
    /// <summary>The characters of <paramref name="candidate"/> that match <paramref name="pattern"/>, a string per range.</summary>
    private static string[] Matched(string pattern, string candidate) =>
        [.. FuzzyMatcher.Match(pattern, candidate)!.Ranges.Select(range => candidate[range])];

    private static IReadOnlyList<string> Rank(string pattern, params string[] candidates) =>
        FuzzyMatcher.Rank(pattern, candidates, static candidate => candidate, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("mw", "MainWindow.cs", "M", "W")]
    [InlineData("main", "src/Ui/MainWindow.cs", "Main")]
    [InlineData("mainw", "MAINWINDOW.CS", "MAINW")]
    [InlineData("srcmain", "src/Ui/MainWindow.cs", "src", "Main")]
    [InlineData("ui/main", "src/Ui/MainWindow.cs", "Ui/Main")]
    [InlineData("ui\\main", "src/Ui/MainWindow.cs", "Ui/Main")]
    [InlineData("ui/main", "src\\Ui\\MainWindow.cs", "Ui\\Main")]
    [InlineData("save as", "File: Save As", "Save", "As")]
    [InlineData(" main ", "MainWindow.cs", "Main")]
    public void FindsThePatternsCharactersInOrder(string pattern, string candidate, params string[] matched) =>
        Matched(pattern, candidate).Should().Equal(matched);

    [Theory]
    [InlineData("wm", "MainWindow")]
    [InlineData("mainz", "MainWindow.cs")]
    [InlineData("mm", "Main")]
    [InlineData("a", "")]
    [InlineData("main", "mai")]
    public void FindsNothingWhenACharacterIsMissingOrOutOfOrder(string pattern, string candidate) =>
        FuzzyMatcher.Match(pattern, candidate).Should().BeNull();

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AnEmptyPatternMatchesEverything(string pattern) {
        var match = FuzzyMatcher.Match(pattern, "Main.cs")!;

        match.Score.Should().Be(0);
        match.Ranges.Should().BeEmpty();
        FuzzyMatcher.Match(pattern, String.Empty).Should().NotBeNull();
        Rank(pattern, "b", "a").Should().Equal(["b", "a"], "they keep their order");
    }

    [Theory]
    [InlineData("настр", "src/Мои Настройки.txt", "Настр")]
    [InlineData("мн", "МоиНастройки.txt", "М", "Н")]
    [InlineData("הגד", "docs/קובץ הגדרות.txt", "הגד")]
    [InlineData("קה", "קובץ הגדרות.txt", "ק", "ה")]
    // The same letter to any reader: a final sigma, and its capital.
    [InlineData("λογοσ", "ΛΌΓΟΣ λόγος λογος.txt", "λογος")]
    [InlineData("éCOLE", "École.md", "École")]
    public void MatchesLettersOutsideAscii(string pattern, string candidate, params string[] matched) =>
        Matched(pattern, candidate).Should().Equal(matched);

    // Turkish has a capital of "i" of its own, which culture rules would ask for.
    [Fact]
    public void MatchesTheSameInEveryCulture() {
        var culture = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Matched("file", "FILE.txt").Should().Equal("FILE");
            Matched("FILE", "file.txt").Should().Equal("file");
        } finally {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void TakesASurrogatePairAsOneCharacter() {
        // An emoji, and a letter with a capital, both outside the Basic Multilingual Plane.
        Matched("🎉b", "a🎉 b.txt").Should().Equal("🎉", "b");
        Matched("\U00010428x", "\U00010400x").Should().Equal("\U00010400x");
        FuzzyMatcher.Match("🎉", "a🎉b")!.Ranges.Should().Equal(1..3);
        // U+1F389 is D83C DF89: its two halves are here, each in another character.
        FuzzyMatcher.Match("\U0001F389", "\U0001F300\U00010389").Should().BeNull();
        // Half a pair is no character, but it's no failure either.
        FuzzyMatcher.Match("\uD83C", "a").Should().BeNull();
        FuzzyMatcher.Match("a", "\uD83Ca\uDF89")!.Ranges.Should().Equal(1..2);
    }

    [Theory]
    // The file's name before the folders, however good the match there.
    [InlineData("model", "model/a.cs", "my_old_editor_label.cs")]
    [InlineData("main", "main/helper.cs", "src/domain.cs")]
    // The start of a word or of a hump before the middle of a word.
    [InlineData("win", "Darwin.cs", "MainWindow.cs")]
    [InlineData("list", "enlist.cs", "filter_list.cs")]
    [InlineData("save", "Unsaved", "File: Save All")]
    [InlineData("mw", "hmwx.cs", "MainWindow.cs")]
    [InlineData("parser", "xparser.cs", "HTMLParser.cs")]
    // Characters side by side before the same ones apart.
    [InlineData("log", "large_object_graph.cs", "logging.cs")]
    // The whole name before a longer one, whatever the folder.
    [InlineData("main.cs", "main.css", "a/very/long/way/down/Main.cs")]
    [InlineData("main", "main_window.cs", "a/very/long/way/down/main.cs")]
    [InlineData("main", "main.test.cs", "a/very/long/way/down/main.cs")]
    [InlineData("save", "File: Save All", "File: Save")]
    // Of two as good, the shorter.
    [InlineData("main", "src/deep/main_a.cs", "src/main_a.cs")]
    // Among the folders too, a folder's start before its middle.
    [InlineData("ui/a", "gui/a.cs", "ui/a.cs")]
    public void PutsTheLikelierMatchFirst(string pattern, string second, string first) {
        Rank(pattern, second, first).Should().Equal(first, second);
        Rank(pattern, first, second).Should().Equal(first, second);
    }

    [Fact]
    public void ScoresTheBestOfTheWaysThePatternFits() {
        // Not "s" of "s", then "e" and the rest further on.
        Matched("search", "seSearchPane.cs").Should().Equal("Search");
        Matched("ab", "a_xab").Should().Equal("ab");
    }

    [Fact]
    public void RankLeavesOutWhatDoesNotMatchAndKeepsTheOrderOfEquals() =>
        Rank("a", "b.cs", "xa.cs", "ya.cs", "a.cs").Should().Equal("a.cs", "xa.cs", "ya.cs");

    [Fact]
    public void RankStopsWhenAskedTo() {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        var rank = () => FuzzyMatcher.Rank("a", ["a"], static candidate => candidate, cancellation.Token);

        rank.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void MatchesALongPatternInALongText() {
        var text = String.Concat(Enumerable.Repeat("folder/", 300)) + "name.cs";

        FuzzyMatcher.Match(text, text)!.Ranges.Should().Equal(0..text.Length);
    }

    // The aim is under 50 ms in the published build, which takes about half of that; a Debug build and a busy CI machine are
    // slower.
    [Theory]
    [InlineData("s")]
    [InlineData("srcmain")]
    [InlineData("services")]
    public void RanksFiftyThousandPathsQuickly(string pattern) {
        string[] folders = ["src/Services", "src/Ui/Panes", "tests/Search/Samples", "docs/architecture", "src/Coloring/Grammars"];
        string[] names = ["MainWindow", "SettingsService", "search_results", "readme", "TextChangeTracker"];
        string[] paths = [.. Enumerable.Range(0, 50_000).Select(index =>
            $"{folders[index % 5]}/Module{index % 97}/{names[index / 5 % 5]}{index}.cs")];
        Rank(pattern, paths[..100]).Should().NotBeEmpty();

        var watch = Stopwatch.StartNew();
        var ranked = Rank(pattern, paths);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
        ranked.Count.Should().BeGreaterThan(1_000);
    }

    [Fact]
    public void RefusesNullArguments() {
        var noPattern = () => FuzzyMatcher.Match(null!, "a");
        var noCandidate = () => FuzzyMatcher.Match("a", null!);
        var noItems = () => FuzzyMatcher.Rank<string>("a", null!, static candidate => candidate);
        var noText = () => FuzzyMatcher.Rank("a", ["a"], null!);

        noPattern.Should().Throw<ArgumentNullException>();
        noCandidate.Should().Throw<ArgumentNullException>();
        noItems.Should().Throw<ArgumentNullException>();
        noText.Should().Throw<ArgumentNullException>();
    }
}
