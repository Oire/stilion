using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Engine.Text;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

public sealed class LineTokenizerTests {
    // Light+ colors as COLORREFs (0x00BBGGRR).
    private const int Comment = 0x008000;
    private const int Keyword = 0xFF0000;
    private const int StringLiteral = 0x1515A3;
    private const int TypeName = 0x997F26;

    private const string Small = """
        // a comment
        public class Sample {
            private string text = "hello";
            /* a block
               still inside */
        }
        """;

    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>
    /// No time limit for a line, so a tokenizer gives what its text alone decides: a grammar's first
    /// lines compile its patterns inside the limit, and on a busy machine a line could run out of
    /// time, and differ from the fresh load it's compared with (<see cref="LineTokenizer.DefaultLineTimeLimit"/>).
    /// </summary>
    private static readonly TimeSpan NoTimeLimit = TimeSpan.MaxValue;

    /// <summary>What the random edits insert: openers and closers of comments, strings and blocks.</summary>
    private static readonly string[] RandomInsertions =
        ["/*", "*/", "\"", "x", "\n", "// ", "<?php ", "?>", "{\n}", "'", "`"];

    private static LineTokenizer Load(string text) {
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.Load(text);
        return tokenizer;
    }

    /// <summary>Simple lines with no comment in them: <c>int value0 = 0;</c> and so on.</summary>
    private static string Statements(int count) =>
        String.Join('\n', Enumerable.Range(0, count).Select(index => $"int value{index} = {index};"));

    /// <summary>The color of the character at <paramref name="position"/>.</summary>
    private static int ColorAt(LineTokenizer tokenizer, int position) =>
        tokenizer.GetRuns(0, tokenizer.LineCount - 1)
            .Single(run => run.Start <= position && position < run.Start + run.Length)
            .Color;

    /// <summary>
    /// Applies the edit from <paramref name="tracker"/>'s text to <paramref name="newText"/>,
    /// tokenizing at once through <paramref name="lastLine"/>, every line by default.
    /// </summary>
    private static LineRange Edit(
        LineTokenizer tokenizer,
        TextChangeTracker tracker,
        string newText,
        int lastLine = Int32.MaxValue
    ) {
        var change = tracker.Update(newText);
        change.Should().NotBeNull();
        return tokenizer.Apply(change!, newText, lastLine);
    }

    /// <summary>
    /// <see cref="Statements"/> with a block comment on lines 30 and 31, so a comment opened before
    /// it runs to line 31 and the state settles at the end of line 30.
    /// </summary>
    private static string StatementsWithACommentAt30(int count) {
        var lines = Statements(count).Split('\n');
        lines[30] = "/* a later comment";
        lines[31] = "   that ends here */";
        return String.Join('\n', lines);
    }

    /// <summary>The tokenizer holds what loading <paramref name="text"/> from scratch would give.</summary>
    private static void ShouldMatchAFreshLoad(LineTokenizer tokenizer, string text) {
        var fresh = Load(text);
        var starts = LineStarts(text);

        tokenizer.LineCount.Should().Be(starts.Count);
        Enumerable.Range(0, tokenizer.LineCount).Select(tokenizer.GetLineStart).Should().Equal(starts);
        tokenizer.GetRuns(0, tokenizer.LineCount - 1).Should().Equal(fresh.GetRuns(0, fresh.LineCount - 1));
    }

    /// <summary>
    /// The tokenizer holds what loading <paramref name="text"/> from scratch with
    /// <paramref name="grammar"/> would give, after the random edits made from <paramref name="seed"/>,
    /// which a failure names.
    /// </summary>
    private static void ShouldMatchAFreshLoad(LineTokenizer tokenizer, IGrammar grammar, string text, int seed) {
        LineTokenizer fresh = new(grammar, LightPlus, NoTimeLimit);
        fresh.Load(text);
        var because = $"the edits from seed {seed} should leave what a fresh load gives";

        tokenizer.LineCount.Should().Be(fresh.LineCount, because);
        Enumerable.Range(0, tokenizer.LineCount).Select(tokenizer.GetLineStart)
            .Should().Equal(LineStarts(text), because);
        tokenizer.GetRuns(0, tokenizer.LineCount - 1).Should().Equal(fresh.GetRuns(0, fresh.LineCount - 1), because);
    }

    private static List<int> LineStarts(string text) {
        List<int> starts = [0];
        for (var index = 0; index < text.Length; index++) {
            if (text[index] == '\n') {
                starts.Add(index + 1);
            }
        }

        return starts;
    }

    [Fact]
    public void ColorsKeywordsStringsAndCommentsWithTheTheme() {
        var tokenizer = Load(Small);

        ColorAt(tokenizer, Small.IndexOf("a comment", StringComparison.Ordinal)).Should().Be(Comment);
        ColorAt(tokenizer, Small.IndexOf("class", StringComparison.Ordinal)).Should().Be(Keyword);
        ColorAt(tokenizer, Small.IndexOf("Sample", StringComparison.Ordinal)).Should().Be(TypeName);
        ColorAt(tokenizer, Small.IndexOf("hello", StringComparison.Ordinal)).Should().Be(StringLiteral);
        ColorAt(tokenizer, Small.IndexOf("a block", StringComparison.Ordinal)).Should().Be(Comment);
        // The next line is inside the comment only because the state carried over.
        ColorAt(tokenizer, Small.IndexOf("still", StringComparison.Ordinal)).Should().Be(Comment);
        ColorAt(tokenizer, Small.IndexOf('=', StringComparison.Ordinal)).Should().Be(LightPlus.DefaultForeground);
    }

    [Fact]
    public void MergesNeighborsOfTheSameColor() {
        var tokenizer = Load(Small);
        var line = Small.Split('\n')[2];
        var lineStart = tokenizer.GetLineStart(2);

        var runs = tokenizer.GetRuns(2, 2);

        // "private" and "string" are both keywords, and the blanks between and after them join them.
        var keyword = lineStart + line.IndexOf("private", StringComparison.Ordinal);
        runs.Should().Contain(new ColorRun(keyword, "private string ".Length, Keyword));
        // The quotes and the text between them are three tokens of one color.
        var literal = lineStart + line.IndexOf('"', StringComparison.Ordinal);
        runs.Should().Contain(new ColorRun(literal, "\"hello\"".Length, StringLiteral));
    }

    [Fact]
    public void RunsCoverEachLineWithNoTwoNeighborsOfTheSameColor() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 120);
        var tokenizer = Load(text);
        var lines = text.Split('\n');

        for (var line = 0; line < tokenizer.LineCount; line++) {
            var runs = tokenizer.GetRuns(line, line);
            var position = tokenizer.GetLineStart(line);
            foreach (var run in runs) {
                run.Start.Should().Be(position);
                run.Length.Should().BePositive();
                position += run.Length;
            }

            position.Should().Be(tokenizer.GetLineStart(line) + lines[line].Length);
            runs.Zip(runs.Skip(1)).Should().NotContain(pair => pair.First.Color == pair.Second.Color);
        }
    }

    [Fact]
    public void GivesALinesRunsRelativeToItsStartAndItsLength() {
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(Small);
        var lines = Small.Split('\n');

        var runs = tokenizer.GetLineRuns(2);

        tokenizer.TokenizedLineCount.Should().Be(3, "the lines up to it are tokenized first");
        var start = tokenizer.GetLineStart(2);
        runs.Should().Equal(Load(Small).GetRuns(2, 2).Select(run => run with { Start = run.Start - start }));
        Enumerable.Range(0, lines.Length).Select(tokenizer.GetLineLength)
            .Should().Equal(lines.Select(line => line.Length));
        ((Func<int>)(() => tokenizer.GetLineLength(lines.Length))).Should().Throw<ArgumentOutOfRangeException>();
        Func<IReadOnlyList<ColorRun>> before = () => tokenizer.GetLineRuns(-1);
        before.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AnEmptyTextHasOneLineWithNoRuns() {
        var tokenizer = Load("");

        tokenizer.LineCount.Should().Be(1);
        tokenizer.GetRuns(0, 0).Should().BeEmpty();
    }

    [Fact]
    public void LoadReplacesWhatWasLoadedBefore() {
        var tokenizer = Load(Statements(50));

        tokenizer.Load(Small);

        ShouldMatchAFreshLoad(tokenizer, Small);
    }

    [Fact]
    public void EditingAWordInsideALineRetokenizesOnlyThatLine() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 300);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var line = Array.FindIndex(
            text.Split('\n'),
            line => line.Contains("var total = 0m;", StringComparison.Ordinal)
        );
        var position = text.IndexOf("var total = 0m;", StringComparison.Ordinal) + "var ".Length;
        var newText = text.Remove(position, "total".Length).Insert(position, "sum");

        var changed = Edit(tokenizer, tracker, newText);

        changed.Should().Be(new LineRange(line, line));
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void InsertingTextOnLine2ShiftsTheRunsOfTheLinesAfterIt() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var before = tokenizer.GetRuns(40, 40);
        const string Inserted = "global ";
        var newText = text.Insert(tokenizer.GetLineStart(2), Inserted);

        var changed = Edit(tokenizer, tracker, newText);

        changed.First.Should().Be(2);
        tokenizer.GetRuns(40, 40)
            .Should().Equal(before.Select(run => run with { Start = run.Start + Inserted.Length }));
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void TypingABlockCommentOpenerRetokenizesToTheEndOfTheFile() {
        var text = Statements(60);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var newText = text.Insert(tokenizer.GetLineStart(3), "/*");

        var changed = Edit(tokenizer, tracker, newText);

        changed.Should().Be(new LineRange(3, 59));
        tokenizer.GetRuns(4, 59).Should().OnlyContain(run => run.Color == Comment);
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void TypingABlockCommentOpenerRetokenizesToTheNextCloser() {
        var text = StatementsWithACommentAt30(60);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var after = tokenizer.GetRuns(31, 59);
        var newText = text.Insert(tokenizer.GetLineStart(3), "/*");

        var changed = Edit(tokenizer, tracker, newText);

        // From line 30 on, the lines were in a comment before too, so the state settles there and
        // the later comment's lines are untouched.
        changed.Should().Be(new LineRange(3, 30));
        tokenizer.GetRuns(4, 31).Should().OnlyContain(run => run.Color == Comment);
        tokenizer.GetRuns(31, 59).Should().Equal(after.Select(run => run with { Start = run.Start + 2 }));
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void TypingTheClosingCommentRestoresTheLinesAfterIt() {
        var text = Statements(60);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var original = tokenizer.GetRuns(4, 59);
        var opened = text.Insert(tokenizer.GetLineStart(3), "/*");
        Edit(tokenizer, tracker, opened);
        var lineThreeEnd = tokenizer.GetLineStart(4) - 1;
        var closed = opened.Insert(lineThreeEnd, "*/");

        var changed = Edit(tokenizer, tracker, closed);

        changed.Should().Be(new LineRange(3, 59));
        tokenizer.GetRuns(4, 59).Should().Equal(original.Select(run => run with { Start = run.Start + 4 }));
        ShouldMatchAFreshLoad(tokenizer, closed);
    }

    [Fact]
    public void DeletingAndInsertingSeveralLinesKeepsLinesAligned() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 200);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);

        // Delete lines 10 to 19.
        var deleted = text.Remove(tokenizer.GetLineStart(10), tokenizer.GetLineStart(20) - tokenizer.GetLineStart(10));
        Edit(tokenizer, tracker, deleted);
        tokenizer.LineCount.Should().Be(190);
        ShouldMatchAFreshLoad(tokenizer, deleted);

        // Paste five lines, one of them opening a comment the last one closes, at line 50.
        var pasted = deleted.Insert(tokenizer.GetLineStart(50), "/* one\ntwo\nthree\nfour */\nint five = 5;\n");
        Edit(tokenizer, tracker, pasted);
        tokenizer.LineCount.Should().Be(195);
        ShouldMatchAFreshLoad(tokenizer, pasted);

        // Replace a selection from the middle of line 3 to the middle of line 7 with two lines.
        var from = tokenizer.GetLineStart(3) + 2;
        var to = tokenizer.GetLineStart(7) + 3;
        var replaced = pasted.Remove(from, to - from).Insert(from, "x\ny");
        Edit(tokenizer, tracker, replaced);
        tokenizer.LineCount.Should().Be(192);
        ShouldMatchAFreshLoad(tokenizer, replaced);
    }

    [Theory]
    [InlineData("", "int x = 1;\n// two")]
    [InlineData("int x = 1;\n// two", "")]
    [InlineData("int x = 1;", "/* int x = 1;")]
    [InlineData("int x = 1;", "int x = 1;\n")]
    [InlineData("int x = 1;\n", "int x = 1;")]
    [InlineData("int x = 1;\nint y = 2;", "int x = 1;\nint y = 2; /*")]
    [InlineData("a\nb\nc", "a\n\nb\nc")]
    public void EditsAtTheEdgesOfTheText(string text, string newText) {
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);

        var changed = Edit(tokenizer, tracker, newText);

        changed.First.Should().BeGreaterThanOrEqualTo(0);
        changed.Last.Should().BeInRange(changed.First, tokenizer.LineCount - 1);
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    // The edits are random, from the seed: a seed that fails is replayed by giving it to a row.
    [Theory]
    // By name: SampleLanguage is internal, and a test method is public.
    [InlineData(nameof(SampleLanguage.CSharp), 0)]
    [InlineData(nameof(SampleLanguage.Php), 1)]
    [InlineData(nameof(SampleLanguage.Cpp), 2)]
    [InlineData(nameof(SampleLanguage.JavaScript), 3)]
    public void ManyEditsLeaveWhatAFreshLoadGives(string languageName, int seed) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var grammar = Catalog.FindGrammar(SampleSources.GetExtension(language))!;
        var text = SampleSources.Build(language, 150);
        LineTokenizer tokenizer = new(grammar, LightPlus, NoTimeLimit);
        tokenizer.Load(text);
        TextChangeTracker tracker = new(text);
        Random random = new(seed);

        for (var step = 0; step < 40; step++) {
            var position = random.Next(text.Length + 1);
            var newText = random.Next(3) == 0 && position < text.Length
                ? text.Remove(position, Math.Min(random.Next(1, 30), text.Length - position))
                : text.Insert(position, RandomInsertions[random.Next(RandomInsertions.Length)]);
            var change = tracker.Update(newText);
            if (change is not null) {
                // Every line at once, or as far as a view somewhere in the text, the rest left for later.
                var lastLine = random.Next(2) == 0 ? Int32.MaxValue : random.Next(text.Length / 20);
                tokenizer.Apply(change, newText, lastLine);
            }

            text = newText;
        }

        ShouldMatchAFreshLoad(tokenizer, grammar, text, seed);
    }

    [Fact]
    public void LoadTokenizesEveryLine() {
        var tokenizer = Load(Statements(40));

        tokenizer.TokenizedLineCount.Should().Be(40);
        tokenizer.IsFullyTokenized.Should().BeTrue();
    }

    [Fact]
    public void LoadLinesFindsTheLinesWithoutTokenizingAny() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 200);
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);

        tokenizer.LoadLines(text);

        tokenizer.LineCount.Should().Be(200);
        tokenizer.TokenizedLineCount.Should().Be(0);
        tokenizer.IsFullyTokenized.Should().BeFalse();
        Enumerable.Range(0, tokenizer.LineCount).Select(tokenizer.GetLineStart).Should().Equal(LineStarts(text));
    }

    [Fact]
    public void GetRunsTokenizesAsFarAsTheLinesAskedFor() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 200);
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(text);

        var runs = tokenizer.GetRuns(20, 29);

        tokenizer.TokenizedLineCount.Should().Be(30);
        runs.Should().Equal(Load(text).GetRuns(20, 29));
    }

    [Fact]
    public void TokenizeForGoesOnInStepsUntilEveryLineIsTokenized() {
        var text = SampleSources.Build(SampleLanguage.CSharp, 300);
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(text);
        tokenizer.GetRuns(0, 9);

        // No time at all still tokenizes one line, so every step gets somewhere.
        tokenizer.TokenizeFor(TimeSpan.Zero).Should().BeFalse();
        tokenizer.TokenizedLineCount.Should().Be(11);

        var steps = 0;
        while (!tokenizer.TokenizeFor(TimeSpan.FromMilliseconds(1))) {
            steps++;
        }

        steps.Should().BePositive("a millisecond isn't enough for 300 lines");
        tokenizer.IsFullyTokenized.Should().BeTrue();
        tokenizer.TokenizeFor(TimeSpan.Zero).Should().BeTrue();
        ShouldMatchAFreshLoad(tokenizer, text);
    }

    [Fact]
    public void AnEditBeyondTheTokenizedLinesTokenizesNothing() {
        var text = Statements(100);
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(text);
        tokenizer.GetRuns(0, 19);
        TextChangeTracker tracker = new(text);
        var newText = text.Insert(text.IndexOf("value60", StringComparison.Ordinal), "/*\n");

        var changed = Edit(tokenizer, tracker, newText, lastLine: 19);

        changed.Should().Be(new LineRange(60, 61));
        tokenizer.TokenizedLineCount.Should().Be(20);
        tokenizer.TakeTokenizedLines().Should().BeEmpty();
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void AnEditTokenizesAtOnceOnlyThroughTheLastLineItIsGiven() {
        var text = Statements(100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var newText = text.Insert(tokenizer.GetLineStart(5), "/*\n");

        var changed = Edit(tokenizer, tracker, newText, lastLine: 12);

        // The comment runs to the end, but the lines after line 12 are tokenized again later.
        changed.Should().Be(new LineRange(5, 12));
        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(5, 12));
        tokenizer.TokenizedLineCount.Should().Be(13);
        tokenizer.IsFullyTokenized.Should().BeFalse();
        tokenizer.IsTokenized(12).Should().BeTrue();
        tokenizer.IsTokenized(13).Should().BeFalse("its state changed, and it isn't tokenized again yet");
        tokenizer.GetRuns(6, 100).Should().OnlyContain(run => run.Color == Comment);
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void AnEditBeforeTheLastLineItIsGivenStopsWhereTheStateSettles() {
        var text = StatementsWithACommentAt30(100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var newText = text.Insert(tokenizer.GetLineStart(3), "/*");

        var changed = Edit(tokenizer, tracker, newText, lastLine: 80);

        changed.Should().Be(new LineRange(3, 30));
        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(3, 30));
        tokenizer.IsFullyTokenized.Should().BeTrue("the lines after line 30 start in the state they did");
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void TokenizeForGoesOnFromWhereAnEditStoppedUntilTheStateSettles() {
        var text = StatementsWithACommentAt30(100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var after = tokenizer.GetRuns(31, 99);
        var newText = text.Insert(tokenizer.GetLineStart(3), "/*");
        Edit(tokenizer, tracker, newText, lastLine: 10);
        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(3, 10));

        tokenizer.TokenizeFor(TimeSpan.FromMinutes(1)).Should().BeTrue();

        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(11, 30));
        tokenizer.GetRuns(4, 31).Should().OnlyContain(run => run.Color == Comment);
        tokenizer.GetRuns(31, 99).Should().Equal(after.Select(run => run with { Start = run.Start + 2 }));
        tokenizer.TakeTokenizedLines().Should().BeEmpty("the lines asked for were tokenized already");
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    [Fact]
    public void AskingForALineAnEditLeftOutOfDateTokenizesUpToItAtOnce() {
        var text = Statements(100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var newText = text.Insert(tokenizer.GetLineStart(3), "/*");
        Edit(tokenizer, tracker, newText, lastLine: 10);
        tokenizer.TakeTokenizedLines();

        var runs = tokenizer.GetLineRuns(40);

        runs.Should().OnlyContain(run => run.Color == Comment);
        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(11, 40));
        tokenizer.TokenizedLineCount.Should().Be(41);
    }

    // Closing the comment before the lines after the view were tokenized again: they start in the
    // state they were tokenized in before it was opened, so nothing after the view is out of date.
    [Fact]
    public void ClosingACommentBeforeTheLinesAfterItAreTokenizedAgainSettlesAtOnce() {
        var text = Statements(100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var original = tokenizer.GetRuns(4, 99);
        var opened = text.Insert(tokenizer.GetLineStart(3), "/*");
        Edit(tokenizer, tracker, opened, lastLine: 10);
        tokenizer.TakeTokenizedLines();
        var closed = opened.Insert(tokenizer.GetLineStart(4) - 1, "*/");

        var changed = Edit(tokenizer, tracker, closed, lastLine: 10);

        changed.Should().Be(new LineRange(3, 10));
        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(3, 10));
        tokenizer.IsFullyTokenized.Should().BeTrue();
        tokenizer.GetRuns(4, 99).Should().Equal(original.Select(run => run with { Start = run.Start + 4 }));
        ShouldMatchAFreshLoad(tokenizer, closed);
    }

    // A second comment opened after the view, while the first one's lines are still to be tokenized
    // again: tokenizing goes on from the first until the state settles, skips the lines up to date,
    // and goes on from the second.
    [Fact]
    public void EditsWhileLinesAreStillToBeTokenizedAgainLeaveWhatAFreshLoadGives() {
        var text = StatementsWithACommentAt30(100);
        var tokenizer = Load(text);
        TextChangeTracker tracker = new(text);
        var opened = text.Insert(tokenizer.GetLineStart(3), "/*");
        Edit(tokenizer, tracker, opened, lastLine: 10);
        var edited = opened.Insert(tokenizer.GetLineStart(60), "/*");
        Edit(tokenizer, tracker, edited, lastLine: 10);
        tokenizer.TokenizedLineCount.Should().Be(11);

        tokenizer.TokenizeFor(TimeSpan.FromMinutes(1)).Should().BeTrue();

        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(11, 30), new LineRange(60, 99));
        ShouldMatchAFreshLoad(tokenizer, edited);
    }

    [Fact]
    public void AnEditAcrossTheEndOfTheTokenizedLinesUntokenizesFromWhereItStarts() {
        var text = Statements(100);
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(text);
        tokenizer.GetRuns(0, 19);
        TextChangeTracker tracker = new(text);
        var start = tokenizer.GetLineStart(15);
        var newText = text.Remove(start, tokenizer.GetLineStart(25) - start).Insert(start, "/*");

        var changed = Edit(tokenizer, tracker, newText, lastLine: 10);

        changed.Should().Be(new LineRange(15, 15));
        tokenizer.TokenizedLineCount.Should().Be(15);
        ShouldMatchAFreshLoad(tokenizer, newText);
    }

    // As above, a seed that fails is replayed by giving it to a row.
    [Theory]
    [InlineData(nameof(SampleLanguage.CSharp), 100)]
    [InlineData(nameof(SampleLanguage.Php), 101)]
    [InlineData(nameof(SampleLanguage.Cpp), 102)]
    [InlineData(nameof(SampleLanguage.JavaScript), 103)]
    public void ManyEditsWhileTokenizingInStepsLeaveWhatAFreshLoadGives(string languageName, int seed) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var grammar = Catalog.FindGrammar(SampleSources.GetExtension(language))!;
        var text = SampleSources.Build(language, 150);
        LineTokenizer tokenizer = new(grammar, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(text);
        TextChangeTracker tracker = new(text);
        Random random = new(seed);

        for (var step = 0; step < 40; step++) {
            // As the controller does: some lines are colored, and some more tokenized when idle.
            if (random.Next(3) == 0) {
                tokenizer.GetRuns(0, random.Next(tokenizer.LineCount));
            } else if (random.Next(2) == 0) {
                tokenizer.TokenizeFor(TimeSpan.Zero);
            }

            var position = random.Next(text.Length + 1);
            var newText = random.Next(3) == 0 && position < text.Length
                ? text.Remove(position, Math.Min(random.Next(1, 30), text.Length - position))
                : text.Insert(position, RandomInsertions[random.Next(RandomInsertions.Length)]);
            var change = tracker.Update(newText);
            if (change is not null) {
                tokenizer.Apply(change, newText, random.Next(tokenizer.LineCount + 10));
            }

            text = newText;
        }

        ShouldMatchAFreshLoad(tokenizer, grammar, text, seed);
    }

    [Fact]
    public void GivesTheGrammarTheDefaultTimeLimitForEachLineOrTheOneGiven() {
        FailingGrammar grammar = new(CSharp);
        LineTokenizer limited = new(grammar, LightPlus);

        limited.Load(Small);

        grammar.LastTimeLimit.Should().Be(TimeSpan.FromMilliseconds(500));
        LineTokenizer.DefaultLineTimeLimit.Should().Be(TimeSpan.FromMilliseconds(500));

        LineTokenizer unlimited = new(grammar, LightPlus, NoTimeLimit);
        unlimited.Load(Small);

        grammar.LastTimeLimit.Should().Be(TimeSpan.MaxValue);
        unlimited.GetRuns(0, unlimited.LineCount - 1).Should().Equal(limited.GetRuns(0, limited.LineCount - 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RejectsATimeLimitThatIsNotPositive(int milliseconds) {
        var act = () => new LineTokenizer(CSharp, LightPlus, TimeSpan.FromMilliseconds(milliseconds));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RejectsMissingArguments() {
        var tokenizer = Load(Small);

        ((Func<LineTokenizer>)(() => new LineTokenizer(null!, LightPlus))).Should().Throw<ArgumentNullException>();
        ((Func<LineTokenizer>)(() => new LineTokenizer(CSharp, null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tokenizer.Load(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tokenizer.LoadLines(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => tokenizer.Apply(null!, Small, 0))).Should().Throw<ArgumentNullException>();
        Action noText = () => tokenizer.Apply(new TextChange(0, "", "x", 0, 0, 0), null!, 0);
        noText.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void RejectsAChangeOutsideTheDocument() {
        var tokenizer = Load("one\ntwo");

        var pastTheEnd = () => tokenizer.Apply(new TextChange(4, "two", "", 1, 1, 0), "one\n", 1);
        var negative = () => tokenizer.Apply(new TextChange(0, "", "x", -1, 0, 0), "xone\ntwo", 1);
        var negativeLastLine = () => tokenizer.Apply(new TextChange(0, "", "x", 0, 0, 0), "xone\ntwo", -1);

        pastTheEnd.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*line 2*2 lines*");
        negative.Should().Throw<ArgumentOutOfRangeException>();
        negativeLastLine.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 6)]
    [InlineData(3, 2)]
    public void RejectsALineRangeOutsideTheDocument(int firstLine, int lastLine) {
        var tokenizer = Load(Small);

        var act = () => tokenizer.GetRuns(firstLine, lastLine);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void RejectsALineStartOutsideTheDocument(int line) {
        var tokenizer = Load(Small);

        var start = () => tokenizer.GetLineStart(line);
        var isTokenized = () => tokenizer.IsTokenized(line);

        start.Should().Throw<ArgumentOutOfRangeException>();
        isTokenized.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void GivesTheLinesTokenizedSinceItWasLastAsked() {
        var text = Statements(100);
        LineTokenizer tokenizer = new(CSharp, LightPlus, NoTimeLimit);
        tokenizer.LoadLines(text);
        tokenizer.TakeTokenizedLines().Should().BeEmpty();

        tokenizer.GetRuns(10, 19);
        tokenizer.TokenizeFor(TimeSpan.Zero);

        tokenizer.TakeTokenizedLines().Should().Equal(new LineRange(0, 20));
        tokenizer.TakeTokenizedLines().Should().BeEmpty();
        tokenizer.IsTokenized(20).Should().BeTrue();
        tokenizer.IsTokenized(21).Should().BeFalse();

        tokenizer.GetRuns(30, 30);
        tokenizer.LoadLines(text);

        tokenizer.TakeTokenizedLines().Should().BeEmpty("loading again forgets them");
    }
}
