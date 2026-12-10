using AwesomeAssertions;
using Oire.Punctum.Editing;

namespace Oire.Punctum.Tests.Editing;

public sealed class TextChangeTrackerTests {
    private const string ThreeLines = "first line\nsecond line\nthird line";

    /// <summary>Tracks <paramref name="oldText"/>, updates it to <paramref name="newText"/> and returns the change.</summary>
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

        change.Should().Be(new TextChange(23, 0, "A\nB\nC\n", 2, 0, 3));
    }

    [Fact]
    public void DeletingSeveralLines() {
        var change = Change("one\ntwo\nthree\nfour\nfive", "one\nfour\nfive");

        change.Should().Be(new TextChange(4, 10, "", 1, 2, 0));
    }

    [Fact]
    public void ReplacingASelectionThatSpansLines() {
        // "line\nsecond line\nthird" is selected and replaced with "X\nY".
        var change = Change(ThreeLines, "first X\nY line");

        change.Should().Be(new TextChange(6, 22, "X\nY", 0, 2, 1));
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

        change.Should().Be(new TextChange(2, 0, "a", 0, 0, 0));
    }

    [Fact]
    public void RepeatedCharacterDeletedDoesNotOverlap() {
        var change = Change("aaa", "aa");

        change.Should().Be(new TextChange(2, 1, "", 0, 0, 0));
    }

    [Fact]
    public void RepeatedLineBreaksDoNotOverlap() {
        var change = Change("a\n\nb", "a\n\n\nb");

        change.Should().Be(new TextChange(3, 0, "\n", 2, 0, 1));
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

        change.Should().Be(new TextChange(1, 2, "\U0001F603", 0, 0, 0));
    }

    [Fact]
    public void ASurrogatePairReplacedByOneWithTheSameLowSurrogate() {
        // U+1F600 is D83D DE00 and U+1F200 is D83C DE00: they end alike, so a plain comparison from
        // the end would take the low surrogate into the common part and split the pair.
        var change = Change("x\U0001F600y", "x\U0001F200y");

        change.Should().Be(new TextChange(1, 2, "\U0001F200", 0, 0, 0));
    }

    [Fact]
    public void OnlyLineFeedsCountAsLineBreaks() {
        // The control gives "\n", never "\r\n"; a stray "\r" is an ordinary character.
        var change = Change("a\nb", "a\nX\rY\nb");

        change.Should().Be(new TextChange(2, 0, "X\rY\n", 1, 0, 1));
    }

    [Fact]
    public void SuccessiveUpdatesCompareWithTheLatestText() {
        TextChangeTracker tracker = new("ab");

        tracker.Update("abc").Should().Be(new TextChange(2, 0, "c", 0, 0, 0));
        tracker.Update("abc\nd").Should().Be(new TextChange(3, 0, "\nd", 0, 0, 1));
        tracker.Update("bc\nd").Should().Be(new TextChange(0, 1, "", 0, 0, 0));
        tracker.Text.Should().Be("bc\nd");
    }

    [Fact]
    public void NullTextThrows() {
        var construct = () => new TextChangeTracker(null!);
        var update = () => new TextChangeTracker("").Update(null!);

        construct.Should().Throw<ArgumentNullException>();
        update.Should().Throw<ArgumentNullException>();
    }
}
