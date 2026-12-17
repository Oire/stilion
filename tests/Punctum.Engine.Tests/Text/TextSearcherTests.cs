using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Punctum.Engine.Text;

namespace Oire.Punctum.Engine.Tests.Text;

public sealed class TextSearcherTests {
    private static readonly TextSearchOptions Plain = new();
    private static readonly TextSearchOptions Regular = new() { IsRegularExpression = true };

    /// <summary>A searcher whose searches stop after 50 ms, so a timeout test doesn't wait a second.</summary>
    private static TextSearcher Quick(string query, TextSearchOptions options) =>
        new(query, options, TimeSpan.FromMilliseconds(50));

    /// <summary>The starts of the matches found one after another with Find Next, from the caret at 0, until it wraps.</summary>
    private static List<int> NextStarts(TextSearcher searcher, string text) {
        List<int> starts = [];
        var (start, length) = (0, 0);
        while (true) {
            var result = searcher.FindNext(text, start, length);
            if (result.Match is not { } match || result.IsWrapped) {
                return starts;
            }

            starts.Add(match.Start);
            (start, length) = (match.Start, match.Length);
        }
    }

    /// <summary><paramref name="text"/> with <paramref name="replaced"/>'s one edit made.</summary>
    private static string Apply(string text, ReplacedText replaced) {
        var edit = replaced.Replacement!;
        return text[..edit.Start] + edit.Text + text[edit.End..];
    }

    [Fact]
    public void FindsTheNextMatchFromTheSelectionsEnd() {
        TextSearcher searcher = new("cat", Plain);
        const string text = "cat dog cat bird cat";

        searcher.FindNext(text, 0, 0).Should().Be(new TextSearchResult(new TextSearchMatch(0, 3), false, null));
        searcher.FindNext(text, 0, 3).Match.Should().Be(new TextSearchMatch(8, 3), "the selection's own match is passed");
        searcher.FindNext(text, 1, 0).Match.Should().Be(new TextSearchMatch(8, 3));
        searcher.FindNext(text, 8, 3).Match.Should().Be(new TextSearchMatch(17, 3));
    }

    [Fact]
    public void WrapsToTheTopAfterTheLastMatch() {
        TextSearcher searcher = new("cat", Plain);
        const string text = "cat dog cat";

        var result = searcher.FindNext(text, 8, 3);

        result.Match.Should().Be(new TextSearchMatch(0, 3));
        result.IsWrapped.Should().BeTrue();
        searcher.FindNext("only cat", 5, 3).Should().Be(
            new TextSearchResult(new TextSearchMatch(5, 3), true, null),
            "the one match wraps to itself"
        );
    }

    [Fact]
    public void FindsThePreviousMatchAndWrapsToTheBottom() {
        TextSearcher searcher = new("cat", Plain);
        const string text = "cat dog cat bird cat";

        searcher.FindPrevious(text, 17, 3).Match.Should().Be(new TextSearchMatch(8, 3));
        searcher.FindPrevious(text, 8, 3).Match.Should().Be(new TextSearchMatch(0, 3));
        searcher.FindPrevious(text, 10, 0).Match.Should().Be(new TextSearchMatch(0, 3), "the match under the caret ends after it");
        searcher.FindPrevious(text, 11, 0).Match.Should().Be(new TextSearchMatch(8, 3));

        var wrapped = searcher.FindPrevious(text, 0, 3);
        wrapped.Match.Should().Be(new TextSearchMatch(17, 3));
        wrapped.IsWrapped.Should().BeTrue();
    }

    [Fact]
    public void SaysWhenTheQueryIsNotThere() {
        TextSearcher searcher = new("fish", Plain);

        searcher.FindNext("cat dog", 0, 0).Should().Be(TextSearchResult.NotFound);
        searcher.FindPrevious("cat dog", 7, 0).Should().Be(TextSearchResult.NotFound);
        searcher.FindNext(String.Empty, 0, 0).IsFound.Should().BeFalse();
        searcher.ReplaceAll("cat dog", "x").Count.Should().Be(0);
        searcher.ReplaceAll("cat dog", "x").Replacement.Should().BeNull();
    }

    [Fact]
    public void IgnoresCaseUnlessMatchCaseIsOn() {
        const string text = "Cat CAT cat";

        NextStarts(new TextSearcher("cat", Plain), text).Should().Equal(0, 4, 8);
        NextStarts(new TextSearcher("cat", new TextSearchOptions { MatchCase = true }), text).Should().Equal(8);
        NextStarts(new TextSearcher("straße", Plain), "STRASSE Straße").Should().Equal([8], "case, not other spellings");
        NextStarts(new TextSearcher("ИМЯ", Plain), "имя Имя").Should().Equal(0, 4);
    }

    [Fact]
    public void FindsWholeWordsOnly() {
        TextSearchOptions whole = new() { WholeWord = true };
        const string text = "cat concat cats cat_x cat. (cat)";

        NextStarts(new TextSearcher("cat", whole), text).Should().Equal(0, 22, 28);
        NextStarts(new TextSearcher("cat", Plain), text).Should().HaveCount(6);
        NextStarts(new TextSearcher("(cat", whole), "x(cat (cats").Should().Equal(
            [1],
            "a boundary only where the query's end is a word character"
        );
        NextStarts(new TextSearcher("имя", whole), "имя имяx имя").Should().Equal(0, 9);
    }

    [Fact]
    public void FindsOverlappingTextWithoutOverlappingTheSelection() {
        TextSearcher searcher = new("aa", Plain);

        NextStarts(searcher, "aaaa").Should().Equal(0, 2);
        searcher.FindNext("aaa", 0, 2).Should().Be(
            new TextSearchResult(new TextSearchMatch(0, 2), true, null),
            "the match after the selection would overlap it"
        );
        searcher.FindNext("aaa", 1, 0).Match.Should().Be(new TextSearchMatch(1, 2), "from the caret, it starts there");
        searcher.FindPrevious("aaaa", 2, 2).Match.Should().Be(new TextSearchMatch(0, 2));
        searcher.ReplaceAll("aaaaa", "b").Replacement.Should().Be(new TextReplacement(0, 4, "bb"));
    }

    [Fact]
    public void RefusesAnEmptyQuery() {
        TextSearcher searcher = new(String.Empty, Plain);

        searcher.Error!.Kind.Should().Be(TextSearchErrorKind.EmptyQuery);
        searcher.FindNext("text", 0, 0).Error!.Kind.Should().Be(TextSearchErrorKind.EmptyQuery);
        searcher.FindPrevious("text", 0, 0).Error!.Kind.Should().Be(TextSearchErrorKind.EmptyQuery);
        searcher.ReplaceAll("text", "x").Error!.Kind.Should().Be(TextSearchErrorKind.EmptyQuery);
        searcher.TryReplace("text", 0, 0, "x", out var edit)!.Kind.Should().Be(TextSearchErrorKind.EmptyQuery);
        edit.Should().BeNull();
        new TextSearcher(String.Empty, Regular).Error!.Kind.Should().Be(TextSearchErrorKind.EmptyQuery);
    }

    [Fact]
    public void FindsEmoji() {
        const string text = "a😀b😀c";
        TextSearcher searcher = new("😀", Plain);

        NextStarts(searcher, text).Should().Equal(1, 4);
        searcher.FindNext(text, 1, 2).Match.Should().Be(new TextSearchMatch(4, 2), "a surrogate pair is two characters");
        NextStarts(new TextSearcher("😀b", new TextSearchOptions { WholeWord = true }), "x😀b 😀bc").Should().Equal(1);
        NextStarts(new TextSearcher(".", Regular), "😀").Should().Equal(
            [0, 1],
            ".NET's . matches each half of a surrogate pair"
        );
        new TextSearcher("😀", Plain).ReplaceAll(text, "🙂").Replacement.Should().Be(new TextReplacement(1, 5, "🙂b🙂"));
    }

    [Fact]
    public void MatchesStartAndEndOfEachLine() {
        const string text = "one\ntwo\n\nthree";

        NextStarts(new TextSearcher("^t", Regular), text).Should().Equal(4, 9);
        NextStarts(new TextSearcher("o$", Regular), text).Should().Equal(6);
        NextStarts(new TextSearcher("^$", Regular), text).Should().Equal([8], "the empty line");
        Apply(text, new TextSearcher("^", Regular).ReplaceAll(text, "// "))
            .Should().Be("// one\n// two\n// \n// three");
    }

    [Fact]
    public void MovesOnFromAnEmptyMatchAtTheCaret() {
        TextSearcher searcher = new("^", Regular);
        const string text = "one\ntwo";

        searcher.FindNext(text, 0, 0).Should().Be(new TextSearchResult(new TextSearchMatch(4, 0), false, null));
        searcher.FindNext(text, 4, 0).Should().Be(new TextSearchResult(new TextSearchMatch(0, 0), true, null));
        searcher.FindPrevious(text, 4, 0).Should().Be(new TextSearchResult(new TextSearchMatch(0, 0), false, null));
        searcher.FindNext("😀", 0, 0).Match.Should().Be(new TextSearchMatch(0, 0), "wrapped, not inside the pair");
    }

    [Fact]
    public void PutsGroupsInTheReplacement() {
        TextSearcher searcher = new(@"(\w+)=(?<value>\d+)", Regular);
        const string text = "a=1, bb=22";

        var replaced = searcher.ReplaceAll(text, "${value}:$1 $$");

        replaced.Count.Should().Be(2);
        replaced.Replacement.Should().Be(new TextReplacement(0, 10, "1:a $, 22:bb $"));
        searcher.TryReplace(text, 5, 5, "[$2]", out var edit).Should().BeNull();
        edit.Should().Be(new TextReplacement(5, 5, "[22]"));
    }

    [Fact]
    public void PutsPlainTextInAsItIs() {
        TextSearcher searcher = new("a.b", Plain);

        searcher.ReplaceAll("a.b axb a.b", "$1 $$").Replacement.Should().Be(new TextReplacement(0, 11, "$1 $$ axb $1 $$"));
        searcher.TryReplace("a.b", 0, 3, "${x}", out var edit).Should().BeNull();
        edit.Should().Be(new TextReplacement(0, 3, "${x}"));
    }

    [Fact]
    public void ReplacesOnlyASelectionThatIsAMatch() {
        TextSearcher searcher = new("cat", Plain);
        const string text = "cat dog cat";

        searcher.TryReplace(text, 8, 3, "cow", out var edit).Should().BeNull();
        edit.Should().Be(new TextReplacement(8, 3, "cow"));
        searcher.TryReplace(text, 8, 2, "cow", out edit).Should().BeNull();
        edit.Should().BeNull("part of a match isn't one");
        searcher.TryReplace(text, 4, 0, "cow", out edit).Should().BeNull();
        edit.Should().BeNull();
        searcher.TryReplace(text, 4, 7, "cow", out edit).Should().BeNull();
        edit.Should().BeNull("a selection with a match in it isn't one");
        new TextSearcher("(?<=dog )cat", Regular).TryReplace(text, 8, 3, "cow", out edit).Should().BeNull();
        edit.Should().Be(new TextReplacement(8, 3, "cow"), "what comes before the selection counts");
    }

    [Fact]
    public void ReplacesEveryMatchInOneEdit() {
        TextSearcher searcher = new("cat", Plain);
        const string text = "a cat, a dog, a cat.";

        var replaced = searcher.ReplaceAll(text, "lion");

        replaced.Count.Should().Be(2);
        replaced.Error.Should().BeNull();
        replaced.Replacement.Should().Be(new TextReplacement(2, 17, "lion, a dog, a lion"));
        Apply(text, replaced).Should().Be("a lion, a dog, a lion.");
    }

    [Fact]
    public void MapsPositionsThroughReplaceAll() {
        // "a cat, a dog, a cat." becomes "a lion, a dog, a lion.".
        var replaced = new TextSearcher("cat", Plain).ReplaceAll("a cat, a dog, a cat.", "lion");

        replaced.MapPosition(0).Should().Be(0);
        replaced.MapPosition(2).Should().Be(2, "a match's start stays");
        replaced.MapPosition(3).Should().Be(2, "inside a match goes to its replacement's start");
        replaced.MapPosition(5).Should().Be(6, "a match's end goes to its replacement's end");
        replaced.MapPosition(9).Should().Be(10, "after a match, by what it added");
        replaced.MapPosition(16).Should().Be(17);
        replaced.MapPosition(19).Should().Be(21);
        replaced.MapPosition(20).Should().Be(22, "the end of the text");

        var shorter = new TextSearcher("cat", Plain).ReplaceAll("cat cat", String.Empty);
        shorter.MapPosition(4).Should().Be(1);
        shorter.MapPosition(7).Should().Be(1);
    }

    [Fact]
    public void WrapsARegularExpressionForWholeWords() {
        TextSearchOptions whole = new() { IsRegularExpression = true, WholeWord = true };

        NextStarts(new TextSearcher("cat|dog", whole), "cats dog hotdog cat").Should().Equal(5, 16);
        NextStarts(new TextSearcher(@"\d+", whole), "12 a34 56").Should().Equal(0, 7);
    }

    [Theory]
    [InlineData("a(b", RegexParseError.InsufficientClosingParentheses)]
    [InlineData("a)b", RegexParseError.InsufficientOpeningParentheses)]
    [InlineData("[ab", RegexParseError.UnterminatedBracket)]
    [InlineData("*a", RegexParseError.QuantifierAfterNothing)]
    [InlineData(@"a\", RegexParseError.UnescapedEndingBackslash)]
    [InlineData(@"(a)\2", RegexParseError.UndefinedNumberedReference)]
    [InlineData("[z-a]", RegexParseError.ReversedCharacterRange)]
    public void ReturnsABadPatternsErrorWithoutThrowing(string pattern, RegexParseError expected) {
        foreach (var options in new[] { Regular, Regular with { WholeWord = true } }) {
            TextSearcher searcher = new(pattern, options);

            searcher.Error!.Kind.Should().Be(TextSearchErrorKind.BadPattern);
            searcher.Error.ParseError.Should().Be(expected);
            searcher.Error.Position.Should().BeInRange(0, pattern.Length, "where in the user's own pattern");
            searcher.Error.Detail.Should().NotBeEmpty();
            searcher.FindNext("a(b", 0, 0).Error.Should().Be(searcher.Error);
            searcher.FindPrevious("a(b", 0, 0).Error.Should().Be(searcher.Error);
            searcher.ReplaceAll("a(b", "x").Error.Should().Be(searcher.Error);
        }

        new TextSearcher(pattern, Plain).Error.Should().BeNull("plain text is found as it is");
    }

    [Fact]
    public void StopsAPatternThatTakesTooLong() {
        // A lookahead needs backtracking, and nested repeats then backtrack without end.
        var searcher = Quick("(a+)+(?=b)c", Regular);
        var text = new string('a', 40) + "b";

        searcher.UsesNonBacktracking.Should().BeFalse();
        searcher.FindNext(text, 0, 0).Error!.Kind.Should().Be(TextSearchErrorKind.TimedOut);
        searcher.FindPrevious(text, 0, 0).Error!.Kind.Should().Be(TextSearchErrorKind.TimedOut);
        searcher.ReplaceAll(text, "x").Error!.Kind.Should().Be(TextSearchErrorKind.TimedOut);
        searcher.ReplaceAll(text, "x").Count.Should().Be(0);
        searcher.TryReplace(text, 0, 0, "x", out _)!.Kind.Should().Be(TextSearchErrorKind.TimedOut);
        TextSearcher.MatchTimeout.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void RunsWithoutBacktrackingWhereItCan() {
        var nested = Quick("(a+)+c", Regular);
        var text = new string('a', 5000) + "b";

        nested.UsesNonBacktracking.Should().BeTrue();
        nested.FindNext(text, 0, 0).Should().Be(TextSearchResult.NotFound, "linear time: no timeout");
        new TextSearcher("cat", Plain).UsesNonBacktracking.Should().BeTrue();
        new TextSearcher(@"(\w)\1", Regular).UsesNonBacktracking.Should().BeFalse("a backreference needs backtracking");
        NextStarts(new TextSearcher(@"(\w)\1", Regular), "abccd ee").Should().Equal(2, 6);
    }

    [Fact]
    public void FindsWhatBacktrackingWouldFind() {
        NextStarts(new TextSearcher("a|ab", Regular), "ab ab").Should().Equal(0, 3);
        new TextSearcher("a|ab", Regular).FindNext("ab", 0, 0).Match.Should().Be(new TextSearchMatch(0, 1));
        new TextSearcher("a+?", Regular).FindNext("aaa", 0, 0).Match.Should().Be(new TextSearchMatch(0, 1), "lazy");
        new TextSearcher("a.*b", Regular).FindNext("a1b2b\nb", 0, 0).Match.Should().Be(
            new TextSearchMatch(0, 5),
            "greedy, and . stops at a line break"
        );
    }

    [Fact]
    public void ClampsASelectionOutsideTheText() {
        TextSearcher searcher = new("cat", Plain);

        searcher.FindNext("cat", 10, 5).Should().Be(new TextSearchResult(new TextSearchMatch(0, 3), true, null));
        searcher.FindPrevious("cat", -4, 2).Match.Should().Be(new TextSearchMatch(0, 3));
    }

    [Theory]
    [InlineData('a', true)]
    [InlineData('Я', true)]
    [InlineData('5', true)]
    [InlineData('_', true)]
    [InlineData('\u0301', true)]
    [InlineData(' ', false)]
    [InlineData('(', false)]
    [InlineData('-', false)]
    public void KnowsWordCharacters(char character, bool expected) =>
        TextSearcher.IsWordCharacter(character).Should().Be(expected);
}
