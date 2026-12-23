using AwesomeAssertions;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.Tests.Text;

public sealed class LineMapTests {
    private const string ThreeLines = "first line\nsecond line\nthird line";

    /// <summary>The line starts <paramref name="map"/> gives, one per line.</summary>
    private static List<int> StartsOf(LineMap map) =>
        [.. Enumerable.Range(0, map.LineCount).Select(map.GetLineStart)];

    /// <summary>The line starts of <paramref name="text"/>, found from the text itself.</summary>
    private static List<int> StartsIn(string text) =>
        [0, .. text.Select((character, index) => (character, index)).Where(c => c.character == '\n').Select(c => c.index + 1)];

    /// <summary>
    /// A map of <paramref name="oldText"/>, given the change the tracker finds from it to
    /// <paramref name="newText"/>; it must hold the same lines as a map of the new text.
    /// </summary>
    private static LineMap Edited(string oldText, string newText) {
        LineMap map = new(oldText);
        TextChangeTracker tracker = new(oldText);

        map.Apply(tracker.Update(newText)!);

        StartsOf(map).Should().Equal(StartsIn(newText));
        map.Length.Should().Be(newText.Length);
        return map;
    }

    [Theory]
    [InlineData("", new[] { 0 })]
    [InlineData("one", new[] { 0 })]
    [InlineData("one\ntwo", new[] { 0, 4 })]
    [InlineData("one\n", new[] { 0, 4 })]
    [InlineData("\n\n", new[] { 0, 1, 2 })]
    public void FindsTheLineStarts(string text, int[] expected) {
        LineMap map = new(text);

        map.LineCount.Should().Be(expected.Length);
        StartsOf(map).Should().Equal(expected);
        map.Length.Should().Be(text.Length);
    }

    [Fact]
    public void SplitsAtLineBreaksAloneNotAtSoftBreaksOrCarriageReturns() {
        LineMap map = new("one\vstill one\rstill one\ntwo");

        map.LineCount.Should().Be(2);
        map.GetLineStart(1).Should().Be(24);
        map.GetLineLength(0).Should().Be(23);
    }

    [Fact]
    public void GivesEachPositionsLineAndColumn() {
        LineMap map = new(ThreeLines);

        map.GetLine(0).Should().Be(0);
        map.GetColumn(0).Should().Be(1);
        // The line break belongs to the line it ends.
        map.GetLine(10).Should().Be(0);
        map.GetColumn(10).Should().Be(11);
        map.GetLine(11).Should().Be(1);
        map.GetColumn(11).Should().Be(1);
        map.GetLine(15).Should().Be(1);
        map.GetColumn(15).Should().Be(5);
        // The end of the text is on the last line.
        map.GetLine(ThreeLines.Length).Should().Be(2);
        map.GetColumn(ThreeLines.Length).Should().Be(11);
    }

    [Fact]
    public void TheEndOfATextEndingInALineBreakIsOnAnEmptyLastLine() {
        LineMap map = new("one\n");

        map.GetLine(4).Should().Be(1);
        map.GetColumn(4).Should().Be(1);
        map.GetLineLength(1).Should().Be(0);
    }

    [Fact]
    public void GivesEachLinesLengthWithoutItsBreak() {
        LineMap map = new(ThreeLines);

        map.GetLineLength(0).Should().Be(10);
        map.GetLineLength(1).Should().Be(11);
        map.GetLineLength(2).Should().Be(10);
    }

    [Fact]
    public void TypingInsideALineMovesTheLinesAfterIt() {
        var map = Edited(ThreeLines, "first line\nsecoXnd line\nthird line");

        map.GetLine(16).Should().Be(1);
        map.GetColumn(16).Should().Be(6);
    }

    [Fact]
    public void DeletingInsideALineMovesTheLinesAfterIt() =>
        Edited(ThreeLines, "first line\nsecnd line\nthird line");

    [Fact]
    public void PressingEnterAddsALine() {
        var map = Edited(ThreeLines, "first line\nsecond\n line\nthird line");

        map.LineCount.Should().Be(4);
    }

    [Fact]
    public void JoiningTwoLinesTakesOneAway() {
        var map = Edited(ThreeLines, "first linesecond line\nthird line");

        map.LineCount.Should().Be(2);
    }

    [Fact]
    public void ReplacingTextAcrossLinesWithMoreLines() =>
        Edited(ThreeLines, "first a\nb\nc\nd line\nthird line");

    [Fact]
    public void ReplacingSeveralLinesWithOne() =>
        Edited("a\nb\nc\nd\ne", "a\nX\ne");

    [Fact]
    public void DeletingEverything() {
        var map = Edited(ThreeLines, "");

        map.LineCount.Should().Be(1);
    }

    [Fact]
    public void FillingAnEmptyText() => Edited("", ThreeLines);

    [Fact]
    public void EditsAtTheStartAndTheEnd() {
        Edited(ThreeLines, "\n" + ThreeLines);
        Edited(ThreeLines, ThreeLines + "\n");
        Edited(ThreeLines, ThreeLines[1..]);
        Edited(ThreeLines, ThreeLines[..^1]);
    }

    [Fact]
    public void AChangeWithItsSlideGivesTheSameLines() {
        const string OldText = "x \n= 1\n";
        const string NewText = "x \n\n= 1\n";
        TextChangeTracker tracker = new(OldText);
        var change = tracker.Update(NewText)!;
        change.SlideLength.Should().BePositive("the inserted line break could have gone before the other");
        LineMap map = new(OldText);

        map.Apply(change.IncludingSlide(NewText));

        StartsOf(map).Should().Equal(StartsIn(NewText));
    }

    [Fact]
    public void ManyEditsAnywhereKeepEveryLineRight() {
        // Edits jump about and move the pending shift both ways, and some take it off entirely.
        Random random = new(12);
        var text = String.Join('\n', Enumerable.Range(0, 200).Select(line => $"line {line}"));
        LineMap map = new(text);
        TextChangeTracker tracker = new(text);
        string[] pieces = ["", "x", "\n", "ab\ncd", "\n\n\n", "\v"];

        for (var edit = 0; edit < 2_000; edit++) {
            var start = random.Next(text.Length + 1);
            var removed = random.Next(Math.Min(12, text.Length - start) + 1);
            var newText = text.Remove(start, removed).Insert(start, pieces[random.Next(pieces.Length)]);
            if (tracker.Update(newText) is { } change) {
                map.Apply(change);
            }

            text = newText;
            if (edit % 50 == 0) {
                StartsOf(map).Should().Equal(StartsIn(text), $"after edit {edit}");
            }
        }

        StartsOf(map).Should().Equal(StartsIn(text));
        map.Length.Should().Be(text.Length);
    }

    [Fact]
    public void ResetFindsTheLinesOfAnotherText() {
        LineMap map = new(ThreeLines);
        map.Apply(new TextChange(0, "", "\n", 0, 0, 1));

        map.Reset("a\nb");

        StartsOf(map).Should().Equal(0, 2);
        map.Length.Should().Be(3);
    }

    [Fact]
    public void RejectsAPositionOrALineOutsideTheText() {
        LineMap map = new(ThreeLines);

        FluentActions.Invoking(() => map.GetLine(-1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => map.GetLine(ThreeLines.Length + 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => map.GetColumn(ThreeLines.Length + 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => map.GetLineStart(3)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => map.GetLineLength(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RejectsAChangePastTheEndOfTheText() {
        LineMap map = new("ab");

        FluentActions.Invoking(() => map.Apply(new TextChange(1, "bc", "", 0, 0, 0)))
            .Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => map.Apply(new TextChange(3, "", "x", 0, 0, 0)))
            .Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => map.Apply(new TextChange(0, "a\n", "", 0, 1, 0)))
            .Should().Throw<ArgumentOutOfRangeException>("the text has no line break to remove");
    }

    [Fact]
    public void RejectsMissingArguments() {
        FluentActions.Invoking(() => new LineMap(null!)).Should().Throw<ArgumentNullException>();
        LineMap map = new("");
        FluentActions.Invoking(() => map.Reset(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => map.Apply(null!)).Should().Throw<ArgumentNullException>();
    }
}
