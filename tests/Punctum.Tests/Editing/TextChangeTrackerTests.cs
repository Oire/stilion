using AwesomeAssertions;
using Oire.Punctum.Editing;

namespace Oire.Punctum.Tests.Editing;

public sealed class TextChangeTrackerTests {
    private const string ThreeLines = "first line\nsecond line\nthird line";

    /// <summary>
    /// Tracks <paramref name="oldText"/>, updates it to <paramref name="newText"/> and returns the
    /// change.
    /// </summary>
    private static TextChange Change(string oldText, string newText) {
        TextChangeTracker tracker = new(oldText);

        var change = tracker.Update(newText);

        change.Should().NotBeNull();
        tracker.Text.Should().Be(newText);
        // Applying the change to the old text must give the new text.
        oldText.Remove(change!.Start, change.RemovedLength).Insert(change.Start, change.InsertedText)
            .Should().Be(newText);

        return change;
    }

    [Fact]
    public void TypingACharacter() {
        var change = Change(ThreeLines, "first line\nsecoXnd line\nthird line");

        change.Should().Be(new TextChange(15, 0, "X", 1, 0, 0));
    }

    [Fact]
    public void DeletingACharacter() {
        var change = Change(ThreeLines, "first line\nsecnd line\nthird line");

        change.Should().Be(new TextChange(14, 1, "", 1, 0, 0));
    }

    [Fact]
    public void PastingSeveralLines() {
        var change = Change(ThreeLines, "first line\nsecond line\nA\nB\nC\nthird line");

        // It may as well have gone in before the line break it follows.
        change.Should().Be(new TextChange(23, 0, "A\nB\nC\n", 2, 0, 3) { SlideLength = 1 });
    }

    [Fact]
    public void DeletingSeveralLines() {
        var change = Change("one\ntwo\nthree\nfour\nfive", "one\nfour\nfive");

        // "e\n" before the deleted lines ends them too, so the deletion may have started there.
        change.Should().Be(new TextChange(4, 10, "", 1, 2, 0) { SlideLength = 2 });
    }

    [Fact]
    public void ReplacingASelectionThatSpansLines() {
        // "line\nsecond line\nthird" is selected and replaced with "X\nY".
        var change = Change(ThreeLines, "first X\nY line");

        // A replacement reaches back to the start of its line.
        change.Should().Be(new TextChange(6, 22, "X\nY", 0, 2, 1) { SlideLength = 6 });
    }

    [Fact]
    public void AnEditAtTheVeryStart() {
        var change = Change(ThreeLines, "// " + ThreeLines);

        change.Should().Be(new TextChange(0, 0, "// ", 0, 0, 0));
    }

    [Fact]
    public void AnEditAtTheVeryEnd() {
        var change = Change(ThreeLines, ThreeLines + "\n");

        change.Should().Be(new TextChange(ThreeLines.Length, 0, "\n", 2, 0, 1));
    }

    [Fact]
    public void DeletingAtTheVeryEnd() {
        var change = Change(ThreeLines, "first line\nsecond line\n");

        change.Should().Be(new TextChange(23, 10, "", 2, 0, 0));
    }

    [Fact]
    public void NoChangeReturnsNull() {
        TextChangeTracker tracker = new(ThreeLines);

        // A different string instance with the same characters is still no change.
        tracker.Update(new string(ThreeLines.AsSpan())).Should().BeNull();
        tracker.Text.Should().Be(ThreeLines);
    }

    [Fact]
    public void EmptyStaysEmpty() {
        TextChangeTracker tracker = new("");

        tracker.Update("").Should().BeNull();
    }

    [Fact]
    public void EmptyToText() {
        var change = Change("", ThreeLines);

        change.Should().Be(new TextChange(0, 0, ThreeLines, 0, 0, 2));
    }

    [Fact]
    public void TextToEmpty() {
        var change = Change(ThreeLines, "");

        change.Should().Be(new TextChange(0, ThreeLines.Length, "", 0, 2, 0));
    }

    [Fact]
    public void RepeatedCharacterInsertedDoesNotOverlap() {
        var change = Change("aa", "aaa");

        change.Should().Be(new TextChange(2, 0, "a", 0, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void RepeatedCharacterDeletedDoesNotOverlap() {
        var change = Change("aaa", "aa");

        change.Should().Be(new TextChange(2, 1, "", 0, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void RepeatedLineBreaksDoNotOverlap() {
        var change = Change("a\n\nb", "a\n\n\nb");

        change.Should().Be(new TextChange(3, 0, "\n", 2, 0, 1) { SlideLength = 2 });
    }

    [Fact]
    public void ASurrogatePairInsertedWhole() {
        // Both emoji start with the same high surrogate, U+D83D, so a plain comparison from the start
        // would take it into the common part and split the pair.
        var change = Change("x\U0001F600y", "x\U0001F603\U0001F600y");

        change.Start.Should().Be(1);
        change.RemovedLength.Should().Be(0);
        change.InsertedText.Should().Be("\U0001F603");
    }

    [Fact]
    public void ASurrogatePairDeletedWhole() {
        var change = Change("x\U0001F603\U0001F600y", "x\U0001F600y");

        change.Start.Should().Be(1);
        change.RemovedLength.Should().Be(2);
        change.InsertedText.Should().BeEmpty();
    }

    [Fact]
    public void ASurrogatePairReplacedByOneWithTheSameHighSurrogate() {
        var change = Change("x\U0001F600y", "x\U0001F603y");

        change.Should().Be(new TextChange(1, 2, "\U0001F603", 0, 0, 0) { SlideLength = 1 });
    }

    [Fact]
    public void ASurrogatePairReplacedByOneWithTheSameLowSurrogate() {
        // U+1F600 is D83D DE00 and U+1F200 is D83C DE00: they end alike, so a plain comparison from
        // the end would take the low surrogate into the common part and split the pair.
        var change = Change("x\U0001F600y", "x\U0001F200y");

        change.Should().Be(new TextChange(1, 2, "\U0001F200", 0, 0, 0) { SlideLength = 1 });
    }

    [Fact]
    public void OnlyLineFeedsCountAsLineBreaks() {
        // The control gives "\n", never "\r\n"; a stray "\r" is an ordinary character.
        var change = Change("a\nb", "a\nX\rY\nb");

        change.Should().Be(new TextChange(2, 0, "X\rY\n", 1, 0, 1) { SlideLength = 1 });
    }

    [Fact]
    public void SuccessiveUpdatesCompareWithTheLatestText() {
        TextChangeTracker tracker = new("ab");

        tracker.Update("abc").Should().Be(new TextChange(2, 0, "c", 0, 0, 0));
        tracker.Update("abc\nd").Should().Be(new TextChange(3, 0, "\nd", 0, 0, 1));
        tracker.Update("bc\nd").Should().Be(new TextChange(0, 1, "", 0, 0, 0));
        tracker.Text.Should().Be("bc\nd");
    }

    // Typing "=" after "x " in "x = 1": comparing the texts puts the new "=" after the old one,
    // but it may as well be the first.
    [Fact]
    public void ACharacterTypedBeforeAnEqualOneMaySlideLeft() {
        var change = Change("x = 1", "x == 1");

        change.Should().Be(new TextChange(3, 0, "=", 0, 0, 0) { SlideLength = 1 });
    }

    [Fact]
    public void ARepeatedTextInsertedMaySlideLeftByWholeRepeats() {
        var change = Change("abab", "ababab");

        change.Start.Should().Be(4);
        change.SlideLength.Should().Be(4, "\"ab\" may have been inserted at 0, 2 or 4");
    }

    [Fact]
    public void ASlideNeverStartsInsideASurrogatePair() {
        // Inserting U+1F600 after one: the slide goes back by the whole pair, not half of it.
        var change = Change("x\U0001F600", "x\U0001F600\U0001F600");

        change.Start.Should().Be(3);
        change.SlideLength.Should().Be(2);
    }

    [Fact]
    public void AnEditThatCanOnlyBeWhereItIsDoesNotSlide() {
        Change(ThreeLines, "first line\nsecoXnd line\nthird line").SlideLength.Should().Be(0);
        Change(ThreeLines, "// " + ThreeLines).SlideLength.Should().Be(0);
    }

    [Fact]
    public void IncludingTheSlideDescribesTheSameEditFromItsEarliestStart() {
        const string OldText = "a\nx = 1";
        const string NewText = "a\n\nx = 1";
        TextChangeTracker tracker = new(OldText);
        var change = tracker.Update("a\nx == 1")!.IncludingSlide("a\nx == 1");

        change.Should().Be(new TextChange(4, 1, "==", 1, 0, 0));
        change.SlideLength.Should().Be(0);

        // A slide over a line break moves the first line, and counts the line break as removed
        // and inserted again.
        tracker = new TextChangeTracker(OldText);
        var lineBreak = tracker.Update(NewText)!;
        lineBreak.Should().Be(new TextChange(2, 0, "\n", 1, 0, 1) { SlideLength = 1 });
        var widened = lineBreak.IncludingSlide(NewText);
        widened.Should().Be(new TextChange(1, 1, "\n\n", 0, 1, 2));
        OldText.Remove(widened.Start, widened.RemovedLength).Insert(widened.Start, widened.InsertedText)
            .Should().Be(NewText);
    }

    [Fact]
    public void NullTextThrows() {
        var construct = () => new TextChangeTracker(null!);
        var update = () => new TextChangeTracker("").Update(null!);

        construct.Should().Throw<ArgumentNullException>();
        update.Should().Throw<ArgumentNullException>();
        ((Func<TextChange>)(() => new TextChange(0, 0, "x", 0, 0, 0).IncludingSlide(null!)))
            .Should().Throw<ArgumentNullException>();
    }
}
