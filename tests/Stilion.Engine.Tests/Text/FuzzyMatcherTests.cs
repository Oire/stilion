using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.Tests.Text;

/// <summary>What <see cref="FuzzyMatcher"/> matches, which match it puts first, and how fast.</summary>
public sealed class FuzzyMatcherTests {
    private static bool Matches(string pattern, string candidate) => Rank(pattern, candidate).Count == 1;

    private static IReadOnlyList<string> Rank(string pattern, params string[] candidates) =>
        FuzzyMatcher.Rank(pattern, candidates, static candidate => candidate, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("mw", "MainWindow.cs")]
    [InlineData("main", "src/Ui/MainWindow.cs")]
    [InlineData("mainw", "MAINWINDOW.CS")]
    [InlineData("srcmain", "src/Ui/MainWindow.cs")]
    [InlineData("ui/main", "src/Ui/MainWindow.cs")]
    [InlineData("ui\\main", "src/Ui/MainWindow.cs")]
    [InlineData("ui/main", "src\\Ui\\MainWindow.cs")]
    [InlineData("save as", "File: Save As")]
    [InlineData(" main ", "MainWindow.cs")]
    public void FindsThePatternsCharactersInOrder(string pattern, string candidate) =>
        Matches(pattern, candidate).Should().BeTrue();

    [Theory]
    [InlineData("wm", "MainWindow")]
    [InlineData("mainz", "MainWindow.cs")]
    [InlineData("mm", "Main")]
    [InlineData("a", "")]
    [InlineData("main", "mai")]
    public void FindsNothingWhenACharacterIsMissingOrOutOfOrder(string pattern, string candidate) =>
        Matches(pattern, candidate).Should().BeFalse();

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AnEmptyPatternMatchesEverything(string pattern) =>
        Rank(pattern, "b", "", "a").Should().Equal(["b", "", "a"], "they keep their order");

    [Theory]
    [InlineData("настр", "src/Мои Настройки.txt")]
    [InlineData("мн", "МоиНастройки.txt")]
    [InlineData("הגד", "docs/קובץ הגדרות.txt")]
    [InlineData("קה", "קובץ הגדרות.txt")]
    // The same letter to any reader: a final sigma, and its capital. An accent makes another one.
    [InlineData("λογοσ", "λογος.txt")]
    [InlineData("éCOLE", "École.md")]
    public void MatchesLettersOutsideAscii(string pattern, string candidate) =>
        Matches(pattern, candidate).Should().BeTrue();

    [Fact]
    public void AnAccentMakesAnotherLetter() => Matches("λογος", "ΛΌΓΟΣ").Should().BeFalse();

    // Turkish has a capital of "i" of its own, which culture rules would ask for.
    [Fact]
    public void MatchesTheSameInEveryCulture() {
        var culture = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Matches("file", "FILE.txt").Should().BeTrue();
            Matches("FILE", "file.txt").Should().BeTrue();
        } finally {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void TakesASurrogatePairAsOneCharacter() {
        // An emoji, and a letter with a capital, both outside the Basic Multilingual Plane.
        Matches("🎉b", "a🎉 b.txt").Should().BeTrue();
        Matches("\U00010428x", "\U00010400x").Should().BeTrue();
        // U+1F389 is D83C DF89: its two halves are here, each in another character.
        Matches("\U0001F389", "\U0001F300\U00010389").Should().BeFalse();
        // Half a pair is no character, but it's no failure either.
        Matches("\uD83C", "a").Should().BeFalse();
        Matches("a", "\uD83Ca\uDF89").Should().BeTrue();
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

    // The first letters found aren't always the best: the second name of each pair has only the way through them.
    [Theory]
    [InlineData("search", "seSearchPane.cs", "seXXarchPane.cs")]
    [InlineData("ab", "a_xab", "a_xxb")]
    public void ScoresTheBestOfTheWaysThePatternFits(string pattern, string first, string second) {
        Rank(pattern, second, first).Should().Equal(first, second);
        Rank(pattern, first, second).Should().Equal(first, second);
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

        Matches(text, text).Should().BeTrue();
        Matches(text + "x", text).Should().BeFalse();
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

        // The quickest of a few: a busy computer may hold up any one of them.
        var quickest = TimeSpan.MaxValue;
        for (var tries = 0; tries < 5 && quickest >= TimeSpan.FromSeconds(1); tries++) {
            var watch = Stopwatch.StartNew();
            Rank(pattern, paths).Count.Should().BeGreaterThan(1_000);
            quickest = watch.Elapsed < quickest ? watch.Elapsed : quickest;
        }

        quickest.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void RefusesNullArguments() {
        var noPattern = () => FuzzyMatcher.Rank(null!, ["a"], static candidate => candidate);
        var noItems = () => FuzzyMatcher.Rank<string>("a", null!, static candidate => candidate);
        var noText = () => FuzzyMatcher.Rank("a", ["a"], null!);

        noPattern.Should().Throw<ArgumentNullException>();
        noItems.Should().Throw<ArgumentNullException>();
        noText.Should().Throw<ArgumentNullException>();
    }
}
