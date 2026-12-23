using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Engine.Text;
using TextMateSharp.Grammars;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>
/// The tracker on a tokenizer's lines, as the controller keeps it: each edit goes to the tracker,
/// then to the tokenizer. Runs given to the tracker are relative to their line; the stretches it
/// gives back are document positions.
/// </summary>
public sealed class ShownColorTrackerTests {
    private const int Default = 0x000000;
    private const int Blue = 0xC00000;
    private const int Green = 0x00A000;
    private const int Unknown = ShownColorTracker.UnknownColor;

    // Line 0 "int a = 1;" 0-9, line 1 "int b = 2;" 11-20, line 2 "" 22, line 3 "end" 23-25.
    private const string Text = "int a = 1;\nint b = 2;\n\nend";

    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    private readonly LineTokenizer lines = new(CSharp, LightPlus);
    private readonly ShownColorTracker tracker;
    private TextChangeTracker changes = new("");

    public ShownColorTrackerTests() => tracker = new ShownColorTracker(lines);

    /// <summary>Loads <paramref name="text"/>, shown all in <see cref="Default"/>.</summary>
    private ShownColorTracker Reset(string text) {
        changes = new TextChangeTracker(text);
        lines.LoadLines(text);
        tracker.Reset(Default);
        return tracker;
    }

    /// <summary>Applies the edit to <paramref name="newText"/> as the controller does, slide included.</summary>
    private void Edit(string newText) {
        var change = changes.Update(newText)!.IncludingSlide(newText);
        tracker.Apply(change);
        lines.Apply(change, newText, 0);
    }

    /// <summary>The stretches of <paramref name="line"/> to color for <paramref name="runs"/>.</summary>
    private List<ColorRun> Differences(int line, params ColorRun[] runs) {
        List<ColorRun> differences = [];
        tracker.AddDifferences(line, runs, differences);
        return differences;
    }

    [Fact]
    public void ResetShowsEveryLineInOneColorAndNoneUpToDate() {
        Reset(Text);

        tracker.LineCount.Should().Be(4);
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 10, Default));
        tracker.GetShown(2).Should().BeEmpty("the line is empty");
        tracker.GetShown(3).Should().Equal(new ColorRun(0, 3, Default));
        Enumerable.Range(0, 4).Should().OnlyContain(line => !tracker.IsUpToDate(line));
    }

    [Fact]
    public void AnEmptyTextHasOneEmptyLine() {
        Reset("");

        tracker.LineCount.Should().Be(1);
        tracker.GetShown(0).Should().BeEmpty();
    }

    [Fact]
    public void NothingDiffersFromWhatIsShown() {
        Reset(Text);

        Differences(1, new ColorRun(0, 10, Default)).Should().BeEmpty();
    }

    [Fact]
    public void OnlyTheStretchesInAnotherColorDifferAsDocumentPositions() {
        Reset(Text);

        var differences = Differences(
            1,
            new ColorRun(0, 4, Blue),
            new ColorRun(4, 4, Default),
            new ColorRun(8, 1, Green),
            new ColorRun(9, 1, Default)
        );

        differences.Should().Equal(new ColorRun(11, 4, Blue), new ColorRun(19, 1, Green));
    }

    [Fact]
    public void AddDifferencesRecordsNothingUntilMarkShown() {
        Reset(Text);
        ColorRun[] runs = [new(0, 4, Blue), new(4, 6, Default)];

        Differences(0, runs).Should().ContainSingle();
        tracker.IsUpToDate(0).Should().BeFalse();
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 10, Default));

        tracker.MarkShown(0, runs);

        tracker.IsUpToDate(0).Should().BeTrue();
        tracker.GetShown(0).Should().Equal(runs);
        Differences(0, runs).Should().BeEmpty("the colors are shown already");
    }

    [Fact]
    public void DifferencesOfTheSameColorNextToEachOtherMerge() {
        Reset("abcdef");
        tracker.MarkShown(0, [new ColorRun(0, 3, Blue), new ColorRun(3, 3, Default)]);

        // Both runs turn green: one stretch to color, not two.
        var differences = Differences(0, new ColorRun(0, 6, Green));

        differences.Should().Equal(new ColorRun(0, 6, Green));
    }

    [Fact]
    public void TypingInsideALineShowsTheTypedTextAsUnknownAndKeepsTheRest() {
        Reset(Text);
        tracker.MarkShown(1, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);

        Edit(Text.Insert(13, "x"));

        tracker.GetShown(1).Should().Equal(
            new ColorRun(0, 2, Blue),
            new ColorRun(2, 1, Unknown),
            new ColorRun(3, 2, Blue),
            new ColorRun(5, 6, Default)
        );
        tracker.IsUpToDate(1).Should().BeFalse("the line the edit touched is out of date");
    }

    [Fact]
    public void TheTypedTextIsAlwaysColored() {
        Reset(Text);
        tracker.MarkShown(1, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        Edit(Text.Insert(13, "x"));

        // "inxt" is one blue word now: only the typed letter's color is unknown.
        var differences = Differences(1, new ColorRun(0, 5, Blue), new ColorRun(5, 6, Default));

        differences.Should().Equal(new ColorRun(13, 1, Blue));
    }

    // Typing "=" after "x " in "x = 1" may as well have inserted the first "=" as the second, and
    // the control gives the typed one the format of the space before it. Both are unknown.
    [Fact]
    public void TypingACharacterEqualToTheOneAfterItShowsBothAsUnknown() {
        Reset("x = 1");
        tracker.MarkShown(0, [new ColorRun(0, 2, Blue), new ColorRun(2, 3, Default)]);

        Edit("x == 1");

        tracker.GetShown(0).Should().Equal(
            new ColorRun(0, 2, Blue),
            new ColorRun(2, 2, Unknown),
            new ColorRun(4, 2, Default)
        );
        Differences(0, new ColorRun(0, 2, Blue), new ColorRun(2, 4, Default))
            .Should().Equal(new ColorRun(2, 2, Default));
    }

    // Deleting one of two equal characters may have deleted either: the one left may show the
    // other's color.
    [Fact]
    public void DeletingOneOfTwoEqualCharactersShowsTheOneLeftAsUnknown() {
        Reset("a\"\"b");
        tracker.MarkShown(0, [new ColorRun(0, 1, Blue), new ColorRun(1, 1, Default), new ColorRun(2, 2, Green)]);

        Edit("a\"b");

        tracker.GetShown(0).Should().Equal(
            new ColorRun(0, 1, Blue),
            new ColorRun(1, 1, Unknown),
            new ColorRun(2, 1, Green)
        );
    }

    [Fact]
    public void DeletingInsideALineKeepsTheColorsAroundIt() {
        Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);

        Edit(Text.Remove(1, 4));

        tracker.GetShown(0).Should().Equal(new ColorRun(0, 1, Blue), new ColorRun(1, 5, Default));
        tracker.IsUpToDate(0).Should().BeFalse();
        tracker.IsUpToDate(1).Should().BeTrue("a line the edit didn't touch keeps its colors");
        tracker.GetShown(1).Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default));
        lines.GetLineStart(1).Should().Be(7);
    }

    [Fact]
    public void PastingLinesSplitsTheLineAndMovesTheRest() {
        Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(3, [new ColorRun(0, 3, Green)]);

        Edit(Text.Insert(4, "x;\nint y;\nint "));

        tracker.LineCount.Should().Be(6);
        // The pasted text ends with the "int " it was pasted after, so it may as well have gone in
        // before it: the "int " is unknown too.
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 6, Unknown));
        tracker.GetShown(1).Should().Equal(new ColorRun(0, 6, Unknown));
        tracker.GetShown(2).Should().Equal(new ColorRun(0, 4, Unknown), new ColorRun(4, 6, Default));
        Enumerable.Range(0, 3).Should().OnlyContain(line => !tracker.IsUpToDate(line));
        tracker.IsUpToDate(5).Should().BeTrue("the last line moved, and kept its colors");
        tracker.GetShown(5).Should().Equal(new ColorRun(0, 3, Green));
    }

    [Fact]
    public void DeletingLinesJoinsWhatWasBeforeAndAfter() {
        Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(3, [new ColorRun(0, 3, Green)]);

        // From after "int" on line 0 to before "end": "int" and "end" make one line.
        Edit("intend");

        tracker.LineCount.Should().Be(1);
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 3, Blue), new ColorRun(3, 3, Green));
        tracker.IsUpToDate(0).Should().BeFalse();
    }

    // A replacement's start can't be told: pasted text that starts like the selection it replaced
    // keeps its own format there, so the line up to it is unknown too.
    [Fact]
    public void ReplacingASelectionAcrossLinesShowsItsLineUpToItAsUnknown() {
        Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Green)]);

        // "a = 1;\nint " becomes "zz".
        Edit(Text.Remove(4, 11).Insert(4, "zz"));

        tracker.LineCount.Should().Be(3);
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 6, Unknown), new ColorRun(6, 6, Green));
        lines.GetLineStart(1).Should().Be(13);
    }

    [Fact]
    public void EditsAtTheVeryStartAndEnd() {
        Reset("ab");
        tracker.MarkShown(0, [new ColorRun(0, 2, Blue)]);

        Edit("xab");
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 1, Unknown), new ColorRun(1, 2, Blue));

        Edit("xab\n");
        tracker.LineCount.Should().Be(2);
        tracker.GetShown(1).Should().BeEmpty();

        Edit("");
        tracker.LineCount.Should().Be(1);
        tracker.GetShown(0).Should().BeEmpty();
    }

    [Fact]
    public void TextPastWhatIsShownDiffers() {
        Reset("ab");

        // The tokenizer's line is longer than the shown one: the rest is unknown, so it's colored.
        var differences = Differences(0, new ColorRun(0, 4, Default));

        differences.Should().Equal(new ColorRun(2, 2, Default));
    }

    [Fact]
    public void InvalidateMarksLinesOutOfDateAndKeepsWhatTheyShow() {
        Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(0, 10, Default)]);
        tracker.MarkShown(3, [new ColorRun(0, 3, Default)]);

        tracker.Invalidate(new LineRange(1, 3));

        tracker.IsUpToDate(0).Should().BeTrue();
        Enumerable.Range(1, 3).Should().OnlyContain(line => !tracker.IsUpToDate(line));
        tracker.GetShown(0).Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default));
    }

    [Fact]
    public void ForgetMakesEveryStretchOfEveryLineDiffer() {
        Reset(Text);
        tracker.MarkShown(0, [new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default)]);
        tracker.MarkShown(1, [new ColorRun(0, 10, Default)]);

        tracker.Forget();

        Enumerable.Range(0, 4).Should().OnlyContain(line => !tracker.IsUpToDate(line) && tracker.GetShown(line).Count == 0);
        Differences(0, new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default))
            .Should().Equal(new ColorRun(0, 4, Blue), new ColorRun(4, 6, Default));
        Differences(1, new ColorRun(0, 10, Default)).Should().Equal(new ColorRun(11, 10, Default));
    }

    [Fact]
    public void AnEditAfterForgetShowsTheTypedTextAsUnknownAndTheRestStillDiffers() {
        Reset(Text);
        tracker.Forget();

        Edit("int ab = 1;\nint b = 2;\n\nend");

        tracker.GetShown(0).Should().Equal(new ColorRun(5, 1, Unknown));
        Differences(0, new ColorRun(0, 11, Default)).Should().Equal(new ColorRun(0, 11, Default));
    }

    [Fact]
    public void RefusesAnEditWhenTheTokenizerIsOutOfStep() {
        Reset(Text);
        lines.LoadLines("one line");

        var apply = () => tracker.Apply(new TextChange(0, "", "x", 0, 0, 0));

        apply.Should().Throw<InvalidOperationException>().WithMessage("*1 lines*4*out of step*");
    }

    [Fact]
    public void RejectsMissingArguments() {
        Reset(Text);

        ((Func<ShownColorTracker>)(() => new ShownColorTracker(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.Apply(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.AddDifferences(0, null!, []))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.AddDifferences(0, [], null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tracker.MarkShown(0, null!))).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void RejectsALineOutsideTheDocument(int line) {
        Reset(Text);

        ((Func<bool>)(() => tracker.IsUpToDate(line))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => tracker.AddDifferences(line, [], []))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => tracker.MarkShown(line, []))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => tracker.Invalidate(new LineRange(0, line)))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RejectsAChangeOutsideTheDocument() {
        Reset("one\ntwo");

        var pastTheEnd = () => tracker.Apply(new TextChange(4, "two", "", 1, 1, 0));

        pastTheEnd.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*line 2*2 lines*");
    }
}
