using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Editing;

namespace Oire.Punctum.Tests.Coloring;

public sealed class ShownColorTrackerTests {
    private const int Default = 0x000000;
    private const int Blue = 0xC00000;
    private const int Green = 0x00A000;
    private const int Unknown = ShownColorTracker.UnknownColor;

    // Line 0 "int a = 1;" 0-9, line 1 "int b = 2;" 11-20, line 2 "" 22, line 3 "end" 23-25.
    private const string Text = "int a = 1;\nint b = 2;\n\nend";

    private static ShownColorTracker Reset(string text) {
        ShownColorTracker tracker = new();
        tracker.Reset(text, Default);
        return tracker;
    }

    /// <summary>Applies the edit from <paramref name="text"/> to <paramref name="newText"/>.</summary>
    private static void Edit(ShownColorTracker tracker, string text, string newText) =>
        tracker.Apply(new TextChangeTracker(text).Update(newText)!);

    /// <summary>The stretches of <paramref name="line"/> to color for <paramref name="runs"/>.</summary>
    private static List<ColorRun> Differences(ShownColorTracker tracker, int line, params ColorRun[] runs) {
        List<ColorRun> differences = [];
        tracker.AddDifferences(line, runs, differences);
        return differences;
    }

    [Fact]
    public void ResetShowsEveryLineInOneColorAndNoneUpToDate() {
        var tracker = Reset(Text);

        tracker.LineCount.Should().Be(4);
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 10, Default));
        tracker.GetShown(2).Should().BeEmpty("the line is empty");
        tracker.GetShown(3).Should().Equal(new ColorRun(0, 3, Default));
        Enumerable.Range(0, 4).Select(tracker.GetLineStart).Should().Equal(0, 11, 22, 23);
        Enumerable.Range(0, 4).Should().OnlyContain(line => !tracker.IsUpToDate(line));
    }

    [Fact]
    public void AnEmptyTextHasOneEmptyLine() {
        var tracker = Reset("");

        tracker.LineCount.Should().Be(1);
        tracker.GetShown(0).Should().BeEmpty();
    }

    [Fact]
    public void NothingDiffersFromWhatIsShown() {
        var tracker = Reset(Text);

        Differences(tracker, 1, new ColorRun(11, 10, Default)).Should().BeEmpty();
    }

    [Fact]
    public void OnlyTheStretchesInAnotherColorDiffer() {
        var tracker = Reset(Text);

        var differences = Differences(
            tracker,
            1,
            new ColorRun(11, 4, Blue),
            new ColorRun(15, 4, Default),
            new ColorRun(19, 1, Green),
            new ColorRun(20, 1, Default)
        );

        differences.Should().Equal(new ColorRun(11, 4, Blue), new ColorRun(19, 1, Green));
    }

    [Fact]
    public void AddDifferencesRecordsNothingUntilMarkShown() {
        var tracker = Reset(Text);
        ColorRun[] runs = [new(0, 4, Blue), new(4, 6, Default)];

        Differences(tracker, 0, runs).Should().ContainSingle();
        tracker.IsUpToDate(0).Should().BeFalse();
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 10, Default));

        tracker.MarkShown(0, runs);

        tracker.IsUpToDate(0).Should().BeTrue();
        tracker.GetShown(0).Should().Equal(runs);
        Differences(tracker, 0, runs).Should().BeEmpty("the colors are shown already");
    }

    [Fact]
    public void ShownRunsAreRelativeToTheirLine() {
        var tracker = Reset(Text);

        tracker.MarkShown(1, [new ColorRun(11, 4, Blue), new ColorRun(15, 6, Default)]);

        tracker.GetShown(1).Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default));
    }

    [Fact]
    public void DifferencesOfTheSameColorNextToEachOtherMerge() {
        var tracker = Reset("abcdef");
        tracker.MarkShown(0, [new ColorRun(0, 3, Blue), new ColorRun(3, 3, Default)]);

        // Both runs turn green: one stretch to color, not two.
        var differences = Differences(tracker, 0, new ColorRun(0, 6, Green));

        differences.Should().Equal(new ColorRun(0, 6, Green));
    }

    [Fact]
    public void TypingInsideALineShowsTheTypedTextAsUnknownAndKeepsTheRest() {
        var tracker = Reset(Text);
        tracker.MarkShown(1, [new ColorRun(11, 4, Blue), new ColorRun(15, 6, Default)]);
        var newText = Text.Insert(13, "x");

        Edit(tracker, Text, newText);

        tracker.GetShown(1).Should().Equal(
            new ColorRun(0, 2, Blue),
            new ColorRun(2, 1, Unknown),
            new ColorRun(3, 2, Blue),
            new ColorRun(5, 6, Default)
        );
        tracker.IsUpToDate(1).Should().BeFalse("the line the edit touched is out of date");
        Enumerable.Range(0, 4).Select(tracker.GetLineStart).Should().Equal(0, 11, 23, 24);
    }

    [Fact]
    public void TheTypedTextIsAlwaysColored() {
        var tracker = Reset(Text);
        tracker.MarkShown(1, [new ColorRun(11, 4, Blue), new ColorRun(15, 6, Default)]);
        Edit(tracker, Text, Text.Insert(13, "x"));

        // "inxt" is one blue word now: only the typed letter's color is unknown.
        var differences = Differences(tracker, 1, new ColorRun(11, 5, Blue), new ColorRun(16, 6, Default));

        differences.Should().Equal(new ColorRun(13, 1, Blue));
    }

    [Fact]
    public void DeletingInsideALineKeepsTheColorsAroundIt() {
        var tracker = Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(11, 4, Blue), new ColorRun(15, 6, Default)]);

        Edit(tracker, Text, Text.Remove(1, 4));

        tracker.GetShown(0).Should().Equal(new ColorRun(0, 1, Blue), new ColorRun(1, 5, Default));
        tracker.IsUpToDate(0).Should().BeFalse();
        tracker.IsUpToDate(1).Should().BeTrue("a line the edit didn't touch keeps its colors");
        tracker.GetShown(1).Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default));
        tracker.GetLineStart(1).Should().Be(7);
    }

    [Fact]
    public void PastingLinesSplitsTheLineAndShiftsTheRest() {
        var tracker = Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(3, [new ColorRun(23, 3, Green)]);
        var newText = Text.Insert(4, "x;\nint y;\nint ");

        Edit(tracker, Text, newText);

        tracker.LineCount.Should().Be(6);
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 2, Unknown));
        tracker.GetShown(1).Should().Equal(new ColorRun(0, 6, Unknown));
        tracker.GetShown(2).Should().Equal(new ColorRun(0, 4, Unknown), new ColorRun(4, 6, Default));
        Enumerable.Range(0, 3).Should().OnlyContain(line => !tracker.IsUpToDate(line));
        tracker.IsUpToDate(5).Should().BeTrue("the last line moved, and kept its colors");
        tracker.GetShown(5).Should().Equal(new ColorRun(0, 3, Green));
        Enumerable.Range(0, 6).Select(tracker.GetLineStart).Should().Equal(0, 7, 14, 25, 36, 37);
    }

    [Fact]
    public void DeletingLinesJoinsWhatWasBeforeAndAfter() {
        var tracker = Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(3, [new ColorRun(23, 3, Green)]);

        // From after "int" on line 0 to before "end": "int" and "end" make one line.
        Edit(tracker, Text, "intend");

        tracker.LineCount.Should().Be(1);
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 3, Blue), new ColorRun(3, 3, Green));
        tracker.IsUpToDate(0).Should().BeFalse();
    }

    [Fact]
    public void ReplacingASelectionAcrossLinesKeepsWhatIsAroundIt() {
        var tracker = Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(11, 4, Blue), new ColorRun(15, 6, Green)]);

        // "a = 1;\nint " becomes "zz".
        Edit(tracker, Text, Text.Remove(4, 11).Insert(4, "zz"));

        tracker.LineCount.Should().Be(3);
        tracker.GetShown(0).Should().Equal(
            new ColorRun(0, 4, Blue),
            new ColorRun(4, 2, Unknown),
            new ColorRun(6, 6, Green)
        );
        Enumerable.Range(0, 3).Select(tracker.GetLineStart).Should().Equal(0, 13, 14);
    }

    [Fact]
    public void EditsAtTheVeryStartAndEnd() {
        var tracker = Reset("ab");
        tracker.MarkShown(0, [new ColorRun(0, 2, Blue)]);

        Edit(tracker, "ab", "xab");
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 1, Unknown), new ColorRun(1, 2, Blue));

        Edit(tracker, "xab", "xab\n");
        tracker.LineCount.Should().Be(2);
        tracker.GetShown(1).Should().BeEmpty();
        tracker.GetLineStart(1).Should().Be(4);

        Edit(tracker, "xab\n", "");
        tracker.LineCount.Should().Be(1);
        tracker.GetShown(0).Should().BeEmpty();
    }

    [Fact]
    public void TextPastWhatIsShownDiffers() {
        var tracker = Reset("ab");

        // The tokenizer's line is longer than the shown one: the rest is unknown, so it's colored.
        var differences = Differences(tracker, 0, new ColorRun(0, 4, Default));

        differences.Should().Equal(new ColorRun(2, 2, Default));
    }

    [Fact]
    public void InvalidateMarksLinesOutOfDateAndKeepsWhatTheyShow() {
        var tracker = Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(11, 10, Default)]);
        tracker.MarkShown(3, [new ColorRun(23, 3, Default)]);

        tracker.Invalidate(new LineRange(1, 3));

        tracker.IsUpToDate(0).Should().BeTrue();
        Enumerable.Range(1, 3).Should().OnlyContain(line => !tracker.IsUpToDate(line));
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default));
    }

    [Fact]
    public void RejectsMissingArguments() {
        var tracker = Reset(Text);

        ((Action)(() => tracker.Reset(null!, Default))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.Apply(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.AddDifferences(0, null!, []))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.AddDifferences(0, [], null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.MarkShown(0, null!))).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void RejectsALineOutsideTheDocument(int line) {
        var tracker = Reset(Text);

        ((Func<bool>)(() => tracker.IsUpToDate(line))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => tracker.AddDifferences(line, [], []))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => tracker.MarkShown(line, []))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => tracker.Invalidate(new LineRange(0, line)))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RejectsAChangeOutsideTheDocument() {
        var tracker = Reset("one\ntwo");

        var pastTheEnd = () => tracker.Apply(new TextChange(4, 3, "", 1, 1, 0));

        pastTheEnd.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*line 2*2 lines*");
    }
}
