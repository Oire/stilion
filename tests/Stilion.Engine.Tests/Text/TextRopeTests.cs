using AwesomeAssertions;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.Tests.Text;

public sealed class TextRopeTests {
    /// <summary>Every character of <paramref name="rope"/>, read one at a time.</summary>
    private static string ReadEach(TextRope rope) => new([.. Enumerable.Range(0, rope.Length).Select(index => rope[index])]);

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("abcd")]
    [InlineData("abcdefghij")]
    public void HoldsTheTextItIsGiven(string text) {
        TextRope rope = new(text, maxChunkLength: 4);

        rope.Length.Should().Be(text.Length);
        rope.ToString().Should().Be(text);
        ReadEach(rope).Should().Be(text);
        rope.ChunkCount.Should().Be((text.Length + 3) / 4);
    }

    [Fact]
    public void ReplacesInsideAChunkAndAcrossChunks() {
        TextRope rope = new("abcdefghij", maxChunkLength: 4);

        rope.Replace(1, 0, "X");
        rope.ToString().Should().Be("aXbcdefghij");
        rope.Replace(2, 6, "");
        rope.ToString().Should().Be("aXhij");
        rope.Replace(0, 5, "0123456789");
        rope.ToString().Should().Be("0123456789");
        rope.Replace(10, 0, "!");
        rope.ToString().Should().Be("0123456789!");
        rope.Replace(0, 11, "");
        rope.ToString().Should().BeEmpty();
        rope.Length.Should().Be(0);
        rope.ChunkCount.Should().Be(0);
        rope.Replace(0, 0, "new");
        rope.ToString().Should().Be("new");
    }

    // A chunk that overflows splits in two halves with room to grow, so typing along adds a chunk
    // only now and then, and a text that only grows never has more than twice the chunks it needs.
    [Fact]
    public void TypingAlongSplitsAChunkOnlyWhenItOverflows() {
        TextRope rope = new(new string('a', 64), maxChunkLength: 16);
        rope.ChunkCount.Should().Be(4);

        for (var typed = 0; typed < 64; typed++) {
            rope.Replace(10 + typed, 0, "b");
        }

        rope.ToString().Should().Be(new string('a', 10) + new string('b', 64) + new string('a', 54));
        rope.ChunkCount.Should().BeLessThanOrEqualTo(2 * ((128 + 15) / 16));
    }

    [Fact]
    public void ManyEditsAnywhereKeepTheText() {
        Random random = new(7);
        var text = String.Concat(Enumerable.Range(0, 300).Select(index => $"line {index}\n"));
        TextRope rope = new(text, maxChunkLength: 8);
        string[] pieces = ["", "x", "\n", "a long piece of text over several chunks", "\U0001F600"];

        for (var edit = 0; edit < 2_000; edit++) {
            var start = random.Next(text.Length + 1);
            var removed = random.Next(Math.Min(30, text.Length - start) + 1);
            var inserted = pieces[random.Next(pieces.Length)];

            rope.Replace(start, removed, inserted);
            text = text.Remove(start, removed).Insert(start, inserted);

            rope.Length.Should().Be(text.Length);
            if (edit % 100 == 0) {
                rope.ToString().Should().Be(text, $"after edit {edit}");
                ReadEach(rope).Should().Be(text, $"after edit {edit}");
            }
        }

        rope.ToString().Should().Be(text);
    }

    [Fact]
    public void ReadsAnyStretch() {
        const string Text = "first line\nsecond line\nthird line";
        TextRope rope = new(Text, maxChunkLength: 5);

        for (var start = 0; start <= Text.Length; start++) {
            for (var length = 0; start + length <= Text.Length; length++) {
                rope.Substring(start, length).Should().Be(Text.Substring(start, length));
            }
        }

        var copied = new char[7];
        rope.CopyTo(9, copied);
        new string(copied).Should().Be("e\nsecon");
    }

    [Fact]
    public void FindsTheCommonStartAcrossChunks() {
        TextRope rope = new("abcdefghij", maxChunkLength: 3);

        rope.CommonPrefixLength(0, "abcdefgXYZ").Should().Be(7);
        rope.CommonPrefixLength(2, "cdefghij").Should().Be(8);
        rope.CommonPrefixLength(2, "cdefghijklm").Should().Be(8, "the text ends first");
        rope.CommonPrefixLength(2, "cde").Should().Be(3, "the other ends first");
        rope.CommonPrefixLength(4, "X").Should().Be(0);
        rope.CommonPrefixLength(10, "a").Should().Be(0);
        rope.CommonPrefixLength(0, "").Should().Be(0);
    }

    [Fact]
    public void FindsTheCommonEndAcrossChunks() {
        var text = String.Concat(Enumerable.Repeat("0123456789", 20));
        TextRope rope = new(text, maxChunkLength: 7);

        rope.CommonSuffixLength(text.Length, "X" + text[50..], Int32.MaxValue).Should().Be(150);
        rope.CommonSuffixLength(text.Length, text, Int32.MaxValue).Should().Be(200);
        rope.CommonSuffixLength(text.Length, text, 120).Should().Be(120, "no more than the most asked for");
        rope.CommonSuffixLength(105, "X" + text[30..105], Int32.MaxValue).Should().Be(75);
        rope.CommonSuffixLength(105, text, Int32.MaxValue).Should().Be(0);
        rope.CommonSuffixLength(10, "ab0123456789", Int32.MaxValue).Should().Be(10, "the text starts there");
        rope.CommonSuffixLength(0, "a", Int32.MaxValue).Should().Be(0);
    }

    [Fact]
    public void FindsTheLastCharacterBeforeAPlace() {
        TextRope rope = new("ab\ncd\nef", maxChunkLength: 2);

        rope.LastIndexOf('\n', 8).Should().Be(5);
        rope.LastIndexOf('\n', 5).Should().Be(2);
        rope.LastIndexOf('\n', 3).Should().Be(2);
        rope.LastIndexOf('\n', 2).Should().Be(-1);
        rope.LastIndexOf('\n', 0).Should().Be(-1);
        rope.LastIndexOf('z', 8).Should().Be(-1);
    }

    // The lines change with the text, or neither does.
    [Fact]
    public void WhatFailsJustBeforeAChangeLeavesTheTextAsItWas() {
        TextRope rope = new("abcdefghij", maxChunkLength: 4);
        var calls = 0;

        FluentActions.Invoking(() => rope.Replace(1, 6, "a longer text", () => throw new InvalidOperationException()))
            .Should().Throw<InvalidOperationException>();

        rope.ToString().Should().Be("abcdefghij");
        ReadEach(rope).Should().Be("abcdefghij");
        rope.ChunkCount.Should().Be(3);

        rope.Replace(1, 6, "a longer text", () => {
            calls++;
            rope.ToString().Should().Be("abcdefghij", "it runs before the change");
        });
        rope.Replace(3, 0, "", () => calls++);
        calls.Should().Be(1, "nothing changed the second time");
        rope.ToString().Should().Be("aa longer texthij");
        ReadEach(rope).Should().Be("aa longer texthij");
    }

    [Fact]
    public void RejectsWhatIsOutsideTheText() {
        TextRope rope = new("abc", maxChunkLength: 2);

        FluentActions.Invoking(() => rope[3]).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope[-1]).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.Replace(2, 2, "x")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.Replace(4, 0, "x")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.Replace(-1, 0, "x")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.Substring(1, 3)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.CommonPrefixLength(4, "a")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.CommonSuffixLength(4, "a", 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => rope.LastIndexOf('a', 4)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new TextRope(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new TextRope("", 0)).Should().Throw<ArgumentOutOfRangeException>();
        rope.ToString().Should().Be("abc", "nothing was changed");
    }
}
