using AwesomeAssertions;
using Oire.Punctum.Engine.Text;

namespace Oire.Punctum.Engine.Tests.Text;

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
        // Applying the change to the old text must give the new text, and what it removed is
        // the old text's.
        oldText.Remove(change!.Start, change.RemovedLength).Insert(change.Start, change.InsertedText)
            .Should().Be(newText);
        oldText.Substring(change.Start, change.RemovedLength).Should().Be(change.RemovedText);

        return change;
    }

    [Fact]
    public void TypingACharacter() {
        var change = Change(ThreeLines, "first line\nsecoXnd line\nthird line");

        change.Should().Be(new TextChange(15, "", "X", 1, 0, 0));
    }

    [Fact]
    public void DeletingACharacter() {
        var change = Change(ThreeLines, "first line\nsecnd line\nthird line");

        change.Should().Be(new TextChange(14, "o", "", 1, 0, 0));
    }

    [Fact]
    public void PastingSeveralLines() {
        var change = Change(ThreeLines, "first line\nsecond line\nA\nB\nC\nthird line");

        // It may as well have gone in before the line break it follows.
        change.Should().Be(new TextChange(23, "", "A\nB\nC\n", 2, 0, 3) { SlideLength = 1 });
    }

    [Fact]
    public void DeletingSeveralLines() {
        var change = Change("one\ntwo\nthree\nfour\nfive", "one\nfour\nfive");

        // "e\n" before the deleted lines ends them too, so the deletion may have started there.
        change.Should().Be(new TextChange(4, "two\nthree\n", "", 1, 2, 0) { SlideLength = 2 });
    }

    [Fact]
    public void ReplacingASelectionThatSpansLines() {
        // "line\nsecond line\nthird" is selected and replaced with "X\nY".
        var change = Change(ThreeLines, "first X\nY line");

        // A replacement reaches back to the start of its line.
        change.Should().Be(new TextChange(6, "line\nsecond line\nthird", "X\nY", 0, 2, 1) { SlideLength = 6 });
    }

    [Fact]
    public void AnEditAtTheVeryStart() {
        var change = Change(ThreeLines, "// " + ThreeLines);

        change.Should().Be(new TextChange(0, "", "// ", 0, 0, 0));
    }

    [Fact]
    public void AnEditAtTheVeryEnd() {
        var change = Change(ThreeLines, ThreeLines + "\n");

        change.Should().Be(new TextChange(ThreeLines.Length, "", "\n", 2, 0, 1));
    }

    [Fact]
    public void DeletingAtTheVeryEnd() {
        var change = Change(ThreeLines, "first line\nsecond line\n");

        change.Should().Be(new TextChange(23, "third line", "", 2, 0, 0));
    }

    [Fact]
    public void TheChangeKeepsTheTextItRemoved() {
        // What an undo announcement says it put back: the removed text, line breaks and all.
        var change = Change(ThreeLines, "first third line");

        change.RemovedText.Should().Be("line\nsecond line\n");
        change.RemovedLength.Should().Be(17);
        change.RemovedLineCount.Should().Be(2);
        change.InsertedText.Should().BeEmpty();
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

        change.Should().Be(new TextChange(0, "", ThreeLines, 0, 0, 2));
    }

    [Fact]
    public void TextToEmpty() {
        var change = Change(ThreeLines, "");

        change.Should().Be(new TextChange(0, ThreeLines, "", 0, 2, 0));
    }

    [Fact]
    public void RepeatedCharacterInsertedDoesNotOverlap() {
        var change = Change("aa", "aaa");

        change.Should().Be(new TextChange(2, "", "a", 0, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void RepeatedCharacterDeletedDoesNotOverlap() {
        var change = Change("aaa", "aa");

        change.Should().Be(new TextChange(2, "a", "", 0, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void RepeatedLineBreaksDoNotOverlap() {
        var change = Change("a\n\nb", "a\n\n\nb");

        change.Should().Be(new TextChange(3, "", "\n", 2, 0, 1) { SlideLength = 2 });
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

        change.Should().Be(new TextChange(1, "\U0001F600", "\U0001F603", 0, 0, 0) { SlideLength = 1 });
    }

    [Fact]
    public void ASurrogatePairReplacedByOneWithTheSameLowSurrogate() {
        // U+1F600 is D83D DE00 and U+1F200 is D83C DE00: they end alike, so a plain comparison from
        // the end would take the low surrogate into the common part and split the pair.
        var change = Change("x\U0001F600y", "x\U0001F200y");

        change.Should().Be(new TextChange(1, "\U0001F600", "\U0001F200", 0, 0, 0) { SlideLength = 1 });
    }

    [Fact]
    public void OnlyLineFeedsCountAsLineBreaks() {
        // The control gives "\n", never "\r\n"; a stray "\r" is an ordinary character.
        var change = Change("a\nb", "a\nX\rY\nb");

        change.Should().Be(new TextChange(2, "", "X\rY\n", 1, 0, 1) { SlideLength = 1 });
    }

    [Fact]
    public void SuccessiveUpdatesCompareWithTheLatestText() {
        TextChangeTracker tracker = new("ab");

        tracker.Update("abc").Should().Be(new TextChange(2, "", "c", 0, 0, 0));
        tracker.Update("abc\nd").Should().Be(new TextChange(3, "", "\nd", 0, 0, 1));
        tracker.Update("bc\nd").Should().Be(new TextChange(0, "a", "", 0, 0, 0));
        tracker.Text.Should().Be("bc\nd");
    }

    // Typing "=" after "x " in "x = 1": comparing the texts puts the new "=" after the old one,
    // but it may as well be the first.
    [Fact]
    public void ACharacterTypedBeforeAnEqualOneMaySlideLeft() {
        var change = Change("x = 1", "x == 1");

        change.Should().Be(new TextChange(3, "", "=", 0, 0, 0) { SlideLength = 1 });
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

        change.Should().Be(new TextChange(4, "=", "==", 1, 0, 0));
        change.SlideLength.Should().Be(0);

        // A slide over a line break moves the first line, and counts the line break as removed
        // and inserted again.
        tracker = new TextChangeTracker(OldText);
        var lineBreak = tracker.Update(NewText)!;
        lineBreak.Should().Be(new TextChange(2, "", "\n", 1, 0, 1) { SlideLength = 1 });
        var widened = lineBreak.IncludingSlide(NewText);
        widened.Should().Be(new TextChange(1, "\n", "\n\n", 0, 1, 2));
        OldText.Remove(widened.Start, widened.RemovedLength).Insert(widened.Start, widened.InsertedText)
            .Should().Be(NewText);
    }

    [Fact]
    public void IncludingTheSlideAddsWhatItSlidOverToTheRemovedText() {
        const string NewText = "one\nfour\nfive";

        var change = Change("one\ntwo\nthree\nfour\nfive", NewText).IncludingSlide(NewText);

        change.Should().Be(new TextChange(2, "e\ntwo\nthree\n", "e\n", 0, 3, 1));
    }

    /// <summary>
    /// Tracks <paramref name="oldText"/>, updates it to <paramref name="newText"/>, made while
    /// <paramref name="selectionLength"/> characters at <paramref name="selectionStart"/> were
    /// selected, and returns the change.
    /// </summary>
    private static TextChange ChangeOverSelection(string oldText, string newText, int selectionStart, int selectionLength) {
        TextChangeTracker tracker = new(oldText);

        var change = tracker.Update(newText, selectionStart, selectionLength);

        change.Should().NotBeNull();
        tracker.Text.Should().Be(newText);
        oldText.Remove(change!.Start, change.RemovedLength).Insert(change.Start, change.InsertedText)
            .Should().Be(newText);
        oldText.Substring(change.Start, change.RemovedLength).Should().Be(change.RemovedText);

        return change;
    }

    // Pasting "string t = 1;" over "string s = 1;": the texts differ only in "s", but the paste
    // gave all of it one format.
    [Fact]
    public void TextPastedOverASelectionReplacesAllOfIt() {
        const string OldText = "a\n  string s = 1;\nb";
        var start = OldText.IndexOf("string", StringComparison.Ordinal);

        var change = ChangeOverSelection(OldText, "a\n  string t = 1;\nb", start, "string s = 1;".Length);

        change.Should().Be(new TextChange(start, "string s = 1;", "string t = 1;", 1, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void TheSameTextPastedOverASelectionReplacesItAll() {
        const string Text = "a\n  string s = 1;\nb";
        var start = Text.IndexOf("string", StringComparison.Ordinal);

        var change = ChangeOverSelection(Text, Text, start, "string s = 1;".Length);

        change.Should().Be(new TextChange(start, "string s = 1;", "string s = 1;", 1, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void TextPastedOverASelectionThatSpansLinesReplacesAllOfIt() {
        // "line\nsecond line\nthird" is selected and replaced with "X\nthird".
        var change = ChangeOverSelection(ThreeLines, "first X\nthird line", 6, 22);

        change.Should().Be(new TextChange(6, "line\nsecond line\nthird", "X\nthird", 0, 2, 1) { SlideLength = 6 });
    }

    [Fact]
    public void TypingOverASelectionReplacesAllOfIt() {
        // "ab" is selected in "xaby" and "b" typed over it.
        var change = ChangeOverSelection("xaby", "xby", 1, 2);

        change.Should().Be(new TextChange(1, "ab", "b", 0, 0, 0) { SlideLength = 1 });
    }

    [Fact]
    public void AChangeWiderThanTheSelectionKeepsItsWidth() {
        // A selection remembered too early, inside what really changed.
        var change = ChangeOverSelection(ThreeLines, "first X line", 8, 2);

        change.Should().Be(new TextChange(6, "line\nsecond line\nthird", "X", 0, 2, 0) { SlideLength = 6 });
    }

    [Fact]
    public void ASelectionTheChangeDoesNotTouchIsIgnored() {
        TextChangeTracker tracker = new(ThreeLines);

        // "first" is selected, and "X" typed in "second".
        tracker.Update("first line\nsecoXnd line\nthird line", 0, 5).Should().Be(new TextChange(15, "", "X", 1, 0, 0));
    }

    [Fact]
    public void ASelectionTheChangeTouchesCounts() {
        // "first" is selected, and "X" written right after it, as a selection no longer there.
        var change = ChangeOverSelection(ThreeLines, "firstX line\nsecond line\nthird line", 0, 5);

        change.Should().Be(new TextChange(0, "first", "firstX", 0, 0, 0));
    }

    // Pasting "s;\n" over "s;" right before a line break: comparing the texts puts the inserted
    // line break after the one that was there, past the selection, but it may as well have gone
    // in at the selection's end.
    [Fact]
    public void AnInsertionThatMaySlideBackToTheSelectionCountsIt() {
        const string OldText = "a\n  s;\n}";
        var start = OldText.IndexOf("s;", StringComparison.Ordinal);
        TextChangeTracker tracker = new(OldText);
        tracker.Update("a\n  s;\n\n}").Should().Be(new TextChange(start + 3, "", "\n", 2, 0, 1) { SlideLength = 1 });

        var change = ChangeOverSelection(OldText, "a\n  s;\n\n}", start, 2);

        change.Should().Be(new TextChange(start, "s;\n", "s;\n\n", 1, 1, 2) { SlideLength = 2 });
    }

    // Pasting "a" over "abb" in "xabbbbbz": comparing the texts puts the removed "bb" past the
    // selection, which a slide back reaches.
    [Fact]
    public void ADeletionThatMaySlideBackToTheSelectionCountsIt() {
        TextChangeTracker tracker = new("xabbbbbz");
        tracker.Update("xabbbz").Should().Be(new TextChange(5, "bb", "", 0, 0, 0) { SlideLength = 3 });

        var change = ChangeOverSelection("xabbbbbz", "xabbbz", 1, 3);

        change.Should().Be(new TextChange(1, "abbbbb", "abbb", 0, 0, 0) { SlideLength = 1 });
    }

    // Pasting "ab" plus a repeat of what follows the selection: the slide runs back over several
    // repeats to the selection's end.
    [Fact]
    public void AnInsertionThatSlidesBackOverRepeatsCountsTheSelection() {
        // "ab" is selected in "xab" + "cdcdcd" and "abcd" pasted over it.
        var change = ChangeOverSelection("xabcdcdcd", "xabcdcdcdcd", 1, 2);

        change.Start.Should().Be(1, "the whole selection counts as replaced");
        change.RemovedLength.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void AnEditWhoseSlideStopsShortOfTheSelectionIsIgnored() {
        TextChangeTracker tracker = new("ab xx");

        // "a" is selected, and "x" typed after the "xx": its slide stops at the space.
        tracker.Update("ab xxx", 0, 1).Should().Be(new TextChange(5, "", "x", 0, 0, 0) { SlideLength = 2 });
    }

    [Fact]
    public void NoSelectionIsTheSameAsUpdate() {
        TextChangeTracker tracker = new(ThreeLines);

        tracker.Update("first line\nsecoXnd line\nthird line", 15, 0).Should().Be(new TextChange(15, "", "X", 1, 0, 0));
        tracker.Update("first line\nsecoXnd line\nthird line", 3, 0).Should().BeNull();
    }

    [Fact]
    public void OnlyThePartOfASelectionInsideTheOldTextCounts() {
        // A selection remembered before the text got shorter reaches past its end.
        var change = ChangeOverSelection("ab", "ab", 1, 10);

        change.Should().Be(new TextChange(1, "b", "b", 0, 0, 0) { SlideLength = 1 });
        new TextChangeTracker("ab").Update("ab", 5, 3).Should().BeNull("the selection is past the end");
        new TextChangeTracker("ab").Update("ab", -3, 2).Should().BeNull("the selection is before the start");
        new TextChangeTracker("ab").Update("ab", 1, Int32.MaxValue).Should().NotBeNull("the length doesn't overflow");
    }

    /// <summary>The line starts of <paramref name="text"/>, found from the text itself.</summary>
    private static List<int> StartsIn(string text) =>
        [0, .. text.Select((character, index) => (character, index)).Where(c => c.character == '\n').Select(c => c.index + 1)];

    /// <summary>The line starts <paramref name="map"/> gives, one per line.</summary>
    private static List<int> StartsOf(LineMap map) => [.. Enumerable.Range(0, map.LineCount).Select(map.GetLineStart)];

    // Told where the edit can be, the tracker compares only that stretch, and must find what
    // comparing the whole texts finds: the change, its slide, the text it removed, and the
    // selection it replaced, whether the stretch is the edit alone or wider, and whether the change
    // slides out of it (typing "a" among more "a"s).
    [Theory]
    [InlineData("first line\nsecond line", 13, 0, "X", 13, 0, 0)]
    [InlineData("first line\nsecond line", 13, 0, "X", 13, 0, 5)]
    [InlineData("x = 1", 3, 0, "=", 3, 0, 2)]
    [InlineData("aaaaaaaaaa", 4, 0, "a", 4, 0, 1)]
    [InlineData("aaaaaaaaaa", 4, 1, "", 5, 0, 1)]
    [InlineData("a\n\n\nb", 2, 0, "\n", 2, 0, 0)]
    [InlineData("string s = 1;", 0, 13, "string t = 1;", 0, 13, 3)]
    [InlineData("string s = 1;", 0, 13, "string s = 1;", 0, 13, 0)]
    [InlineData("xabbbbbz", 1, 3, "a", 1, 3, 2)]
    [InlineData("ab", 0, 2, "", 0, 2, 0)]
    [InlineData("", 0, 0, "abc\ndef", 0, 0, 0)]
    [InlineData("x\U0001F600y", 1, 2, "\U0001F603", 1, 2, 0)]
    [InlineData("x\U0001F600y", 1, 2, "\U0001F200", 1, 2, 1)]
    public void AChangeFoundWithinAStretchIsTheOneTheWholeTextsGive(
        string oldText,
        int start,
        int removed,
        string inserted,
        int selectionStart,
        int selectionLength,
        int margin
    ) {
        var newText = oldText.Remove(start, removed).Insert(start, inserted);
        var expected = new TextChangeTracker(oldText).Update(newText, selectionStart, selectionLength);
        var windowStart = Math.Max(0, start - margin);
        var windowEnd = Math.Min(oldText.Length, start + removed + margin);
        TextChangeTracker tracker = new(oldText, maxChunkLength: 3);

        var change = tracker.UpdateWithin(
            windowStart,
            windowEnd - windowStart,
            newText[windowStart..(windowEnd + newText.Length - oldText.Length)],
            selectionStart,
            selectionLength
        );

        change.Should().Be(expected);
        tracker.Text.Should().Be(newText);
        StartsOf(tracker.Lines).Should().Equal(StartsIn(newText));
        if (change is not null) {
            tracker.IncludeSlide(change).Should().Be(change.IncludingSlide(newText));
        }
    }

    [Fact]
    public void ManyChangesFoundWithinStretchesAreTheOnesTheWholeTextsGive() {
        Random random = new(5);
        var text = String.Concat(Enumerable.Range(0, 100).Select(index => index % 7 == 0 ? "aaaa\n" : $"line {index}\n"));
        TextChangeTracker tracker = new(text, maxChunkLength: 16);
        string[] pieces = ["", "a", "\n", "aa\naa", "line", "\U0001F600", "x = 1"];

        for (var edit = 0; edit < 2_000; edit++) {
            var start = random.Next(text.Length + 1);
            var removed = random.Next(Math.Min(10, text.Length - start) + 1);
            var newText = text.Remove(start, removed).Insert(start, pieces[random.Next(pieces.Length)]);
            var selectionStart = random.Next(2) == 0 ? start : start + random.Next(-3, 4);
            var selectionLength = random.Next(2) == 0 ? removed : random.Next(5);
            var windowStart = Math.Max(0, start - random.Next(4));
            var windowEnd = Math.Min(text.Length, start + removed + random.Next(4));
            var expected = new TextChangeTracker(text).Update(newText, selectionStart, selectionLength);

            var change = tracker.UpdateWithin(
                windowStart,
                windowEnd - windowStart,
                newText[windowStart..(windowEnd + newText.Length - text.Length)],
                selectionStart,
                selectionLength
            );

            change.Should().Be(expected, $"edit {edit} replaced {removed} at {start}");
            if (change is not null) {
                tracker.IncludeSlide(change).Should().Be(change.IncludingSlide(newText), $"edit {edit}");
            }

            text = newText;
            tracker.Length.Should().Be(text.Length);
            if (edit % 100 == 0) {
                tracker.Text.Should().Be(text, $"after edit {edit}");
                StartsOf(tracker.Lines).Should().Equal(StartsIn(text), $"after edit {edit}");
            }
        }

        tracker.Text.Should().Be(text);
        StartsOf(tracker.Lines).Should().Equal(StartsIn(text));
    }

    [Fact]
    public void KeepsTheLinesWithEachChange() {
        TextChangeTracker tracker = new(ThreeLines);

        tracker.Update("first line\nA\nB\nsecond line\nthird line");

        tracker.Lines.LineCount.Should().Be(5);
        StartsOf(tracker.Lines).Should().Equal(StartsIn(tracker.Text));
        tracker.Update("one line");
        tracker.Lines.LineCount.Should().Be(1);
    }

    [Fact]
    public void ResetStartsOverWithTheSameLines() {
        TextChangeTracker tracker = new(ThreeLines);
        var lines = tracker.Lines;

        tracker.Reset("a\nb");

        tracker.Text.Should().Be("a\nb");
        tracker.Length.Should().Be(3);
        tracker.Lines.Should().BeSameAs(lines);
        StartsOf(lines).Should().Equal(0, 2);
        tracker.Update("a\nbc").Should().Be(new TextChange(3, "", "c", 1, 0, 0));
    }

    [Fact]
    public void GivesAnyStretchOfItsText() {
        TextChangeTracker tracker = new(ThreeLines, maxChunkLength: 4);

        tracker.GetText(6, 10).Should().Be("line\nsecon");
        tracker.GetText(0, 0).Should().BeEmpty();
        FluentActions.Invoking(() => tracker.GetText(30, 10)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AStretchOutsideTheTextThrows() {
        TextChangeTracker tracker = new("abc");

        FluentActions.Invoking(() => tracker.UpdateWithin(-1, 0, "x", 0, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => tracker.UpdateWithin(2, 2, "x", 0, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => tracker.UpdateWithin(0, -1, "x", 0, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => tracker.UpdateWithin(0, 0, null!, 0, 0)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => tracker.IncludeSlide(null!)).Should().Throw<ArgumentNullException>();
        tracker.Text.Should().Be("abc", "nothing was changed");
    }

    [Fact]
    public void NullTextThrows() {
        var construct = () => new TextChangeTracker(null!);
        var update = () => new TextChangeTracker("").Update(null!);
        var updateOverSelection = () => new TextChangeTracker("").Update(null!, 0, 0);

        construct.Should().Throw<ArgumentNullException>();
        update.Should().Throw<ArgumentNullException>();
        updateOverSelection.Should().Throw<ArgumentNullException>();
        ((Func<TextChange>)(() => new TextChange(0, "", "x", 0, 0, 0).IncludingSlide(null!)))
            .Should().Throw<ArgumentNullException>();
    }
}
