using AwesomeAssertions;
using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.Tests.EditorConfig;

/// <summary>What saving does to a text for <c>trim_trailing_whitespace</c> and <c>insert_final_newline</c>.</summary>
public sealed class SaveTidierTests {
    private static readonly EditorConfigProperties Both = new() {
        TrimTrailingWhitespace = true,
        InsertFinalNewline = true,
    };

    private static readonly EditorConfigProperties TrimOnly = new() { TrimTrailingWhitespace = true };

    private static readonly EditorConfigProperties FinalNewlineOnly = new() { InsertFinalNewline = true };

    /// <summary><paramref name="text"/> with <paramref name="tidied"/>'s one replacement made, checked against its edits made one by one.</summary>
    private static string Apply(string text, TidiedText tidied) {
        var oneByOne = text;
        foreach (var edit in tidied.Edits.Reverse()) {
            oneByOne = oneByOne[..edit.Start] + edit.Text + oneByOne[edit.End..];
        }

        var result = tidied.ApplyTo(text);
        result.Should().Be(oneByOne);
        return result;
    }

    [Theory]
    [InlineData("a  \nb\t\nc", "a\nb\nc")]
    [InlineData("a \t \n\n  \nb", "a\n\n\nb")]
    [InlineData("  indented stays  \n", "  indented stays\n")]
    [InlineData("last line too   ", "last line too")]
    [InlineData("no-break space\u00A0\u3000\n", "no-break space\n")]
    public void TrimsSpacesAndTabsAtTheEndOfEveryLine(string text, string expected) =>
        Apply(text, SaveTidier.Tidy(text, TrimOnly)!).Should().Be(expected);

    [Theory]
    [InlineData("text", "text\n")]
    [InlineData("line\nlast", "line\nlast\n")]
    public void AddsAFinalLineBreak(string text, string expected) =>
        Apply(text, SaveTidier.Tidy(text, FinalNewlineOnly)!).Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData("ends\n")]
    [InlineData("ends\n\n")]
    public void LeavesATextThatNeedsNothingAlone(string text) =>
        SaveTidier.Tidy(text, Both).Should().BeNull();

    [Fact]
    public void LeavesAnEmptyTextEmptyAndATextOfWhitespaceAloneEmpty() {
        SaveTidier.Tidy(String.Empty, FinalNewlineOnly).Should().BeNull();
        Apply("   ", SaveTidier.Tidy("   ", Both)!).Should().BeEmpty();
    }

    [Fact]
    public void TrimsAndAddsTheFinalLineBreakInOneReplacementFromTheFirstEditToTheLast() {
        const string text = "keep\nfirst  \nmiddle\nlast \t";

        var tidied = SaveTidier.Tidy(text, Both)!;

        tidied.Replacement.Should().Be(new TextReplacement(10, text.Length - 10, "\nmiddle\nlast\n"));
        Apply(text, tidied).Should().Be("keep\nfirst\nmiddle\nlast\n");
        tidied.Edits.Should().HaveCount(3);
    }

    [Fact]
    public void FalseOrNothingSetLeavesTheTextAsItIs() {
        EditorConfigProperties no = new() { TrimTrailingWhitespace = false, InsertFinalNewline = false };

        SaveTidier.Tidy("a  \nb", no).Should().BeNull();
        SaveTidier.Tidy("a  \nb\n\n", no).Should().BeNull("a final line break is never taken away");
        SaveTidier.Tidy("a  \nb", EditorConfigProperties.None).Should().BeNull();
    }

    [Fact]
    public void MapsPositionsFromTheOldTextToTheTidiedOne() {
        const string text = "ab  \ncd \nef";
        var tidied = SaveTidier.Tidy(text, Both)!;

        tidied.MapPosition(0).Should().Be(0);
        tidied.MapPosition(2).Should().Be(2, "the end of the text before the whitespace stays");
        tidied.MapPosition(3).Should().Be(2, "inside taken-away whitespace goes to where it was");
        tidied.MapPosition(4).Should().Be(2, "the line break moves back by what was taken");
        tidied.MapPosition(6).Should().Be(4);
        tidied.MapPosition(9).Should().Be(6);
        tidied.MapPosition(text.Length).Should().Be(8, "the end stays before the line break added after it");
    }
}
