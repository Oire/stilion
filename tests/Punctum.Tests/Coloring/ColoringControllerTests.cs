using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Ui;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// The controller of a shown spike window, which colors C# in Light+, with a few hundred lines
/// from <see cref="SampleSources"/>: more than the view and its margin hold.
/// </summary>
public sealed class ColoringControllerTests {
    private const int LineCount = 300;

    /// <summary>Light+'s comment color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>).</summary>
    private const int Comment = 0x008000;

    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    /// <summary>A few hundred lines of C#.</summary>
    private static string Sample { get; } = SampleSources.Build(SampleLanguage.CSharp, LineCount);

    /// <summary>
    /// C# with its block comments made line comments, so a typed <c>/*</c> runs to the end of the
    /// file.
    /// </summary>
    private static string WithoutBlockComments { get; } =
        SampleSources.Build(SampleLanguage.CSharp, LineCount).Replace("/*", "//", StringComparison.Ordinal)
            .Replace("*/", "//", StringComparison.Ordinal);

    /// <summary>
    /// Shows a spike window, loads <paramref name="text"/> through its controller, runs
    /// <paramref name="body"/>, and cleans up.
    /// </summary>
    private static Task WithWindow(string text, Func<SpikeWindow, Task> body) => Gui.Run(async () => {
        SpikeWindow window = new();
        try {
            window.Show();
            window.Coloring.Load(text);
            await body(window);
        } finally {
            window.Destroy();
        }
    });

    private static Task WithWindow(string text, Action<SpikeWindow> body) => WithWindow(text, window => {
        body(window);
        return Task.CompletedTask;
    });

    /// <summary>
    /// The colors a fresh tokenizer gives the text the control holds now, in
    /// <paramref name="theme"/>, Light+ by default.
    /// </summary>
    private static LineTokenizer Expected(TextCtrl editor, ThemeColors? theme = null) {
        LineTokenizer tokenizer = new(CSharp, theme ?? LightPlus);
        tokenizer.Load(editor.Value);
        return tokenizer;
    }

    /// <summary>Whether every run of <paramref name="lines"/> shows in its color, at its start and its end.</summary>
    private static bool ShowTheirColors(SpikeWindow window, LineTokenizer expected, LineRange lines) {
        var colorizer = window.Coloring.Colorizer;
        return expected.GetRuns(lines.First, lines.Last).All(run =>
            colorizer.GetColor(run.Start) == run.Color && colorizer.GetColor(run.Start + run.Length - 1) == run.Color);
    }

    private static void ShouldShowTheirColors(SpikeWindow window, LineTokenizer expected, LineRange lines) {
        var colorizer = window.Coloring.Colorizer;
        foreach (var run in expected.GetRuns(lines.First, lines.Last)) {
            colorizer.GetColor(run.Start).Should().Be(run.Color, $"the run at {run.Start} starts in its color");
            colorizer.GetColor(run.Start + run.Length - 1)
                .Should().Be(run.Color, $"the run at {run.Start} ends in its color");
        }
    }

    /// <summary>The first line from <paramref name="first"/> on with text in colors other than the default.</summary>
    private static int FirstLineWithColors(LineTokenizer expected, int first) =>
        Enumerable.Range(first, expected.LineCount - first)
            .First(line => expected.GetRuns(line, line).Any(run => run.Color != LightPlus.DefaultForeground));

    /// <summary>
    /// <paramref name="line"/> has text in colors other than the default, and all of it is still in
    /// the default color.
    /// </summary>
    private static void ShouldNotBeColored(SpikeWindow window, LineTokenizer expected, int line) {
        var colored = expected.GetRuns(line, line).Where(run => run.Color != LightPlus.DefaultForeground).ToList();
        colored.Should().NotBeEmpty($"line {line} has something to color");
        colored.Should().OnlyContain(
            run => window.Coloring.Colorizer.GetColor(run.Start) == LightPlus.DefaultForeground,
            $"line {line} isn't colored"
        );
    }

    /// <summary>The lines the controller keeps colored now.</summary>
    private static LineRange ColoredLines(SpikeWindow window) =>
        new Viewport(window.Editor).GetLines(window.Editor.LineCount);

    /// <summary>
    /// Writes <paramref name="text"/> at <paramref name="position"/> as typing does, raising
    /// <see cref="TextCtrl.TextChanged"/>.
    /// </summary>
    private static void Type(TextCtrl editor, int position, string text) {
        editor.SetSelection(position, position);
        editor.WriteText(text);
    }

    /// <summary>
    /// Selects the text from <paramref name="start"/> up to <paramref name="end"/> and waits for
    /// the idle time after it, as a selection made with the keyboard or the mouse has before the
    /// paste or the typing that replaces it.
    /// </summary>
    private static async Task SelectAndWaitForIdle(TextCtrl editor, int start, int end) {
        editor.SetSelection(start, end);
        await WaitForIdle(editor);
    }

    /// <summary>Waits for the idle time, in which the controller colors what needs it in view.</summary>
    private static async Task WaitForIdle(TextCtrl editor) {
        var idleCount = 0;
        void OnIdle(object? sender, IdleEventArgs e) {
            e.Skip();
            idleCount++;
        }

        editor.Idle += OnIdle;
        try {
            // Two, so the controller's own handler has had one whichever runs first.
            await Gui.WaitUntil(() => idleCount >= 2);
        } finally {
            editor.Idle -= OnIdle;
        }
    }

    /// <summary>
    /// Scrolls to <paramref name="position"/> and waits until the lines in view show
    /// <paramref name="expected"/>'s colors.
    /// </summary>
    /// <remarks>
    /// The insertion point goes there too: the window may take the focus at any moment (it does
    /// when nothing else holds the foreground), and RichEdit then scrolls back to the insertion
    /// point.
    /// </remarks>
    private static async Task ScrollToAndWait(SpikeWindow window, LineTokenizer expected, int position) {
        window.Editor.InsertionPoint = position;
        window.Editor.ShowPosition(position);
        await Gui.WaitUntil(() => ShowTheirColors(window, expected, ColoredLines(window)));
    }

    [Fact]
    public Task ColorsTheLinesInViewAfterLoading() => WithWindow(Sample, window => {
        var expected = Expected(window.Editor);
        var lines = ColoredLines(window);
        lines.First.Should().Be(0);
        lines.Last.Should().BeLessThan(LineCount - 100, "the view and its margin hold far fewer lines than the file");

        ShouldShowTheirColors(window, expected, lines);
        ShouldNotBeColored(window, expected, FirstLineWithColors(expected, lines.Last + 1));
    });

    [Fact]
    public Task SetsTheThemesDefaultColorOnLoading() => WithWindow("", window => {
        // Dark+, since Light+'s default is the black the control starts with, which proves nothing.
        var editor = window.Editor;
        window.Coloring.Dispose();
        using ColoringController coloring = new(editor, CSharp, DarkPlus);
        const string Text = "var sum = a + b;";

        coloring.Load(Text);

        LineTokenizer expected = new(CSharp, DarkPlus);
        expected.Load(Text);
        var plain = expected.GetRuns(0, 0).Where(run => run.Color == DarkPlus.DefaultForeground).ToList();
        plain.Should().NotBeEmpty("the operators have no color of their own");
        plain.Should().OnlyContain(run => coloring.Colorizer.GetColor(run.Start) == DarkPlus.DefaultForeground);
        DarkPlus.DefaultForeground.Should().NotBe(LightPlus.DefaultForeground);
    });

    [Fact]
    public Task ColorsTheLinesThatComeIntoViewWhenScrolling() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), async window => {
            var expected = Expected(window.Editor);
            var before = ColoredLines(window);

            await ScrollToAndWait(window, expected, window.Editor.LastPosition);

            var after = ColoredLines(window);
            after.Last.Should().Be(LineCount - 1);
            after.First.Should().BeGreaterThan(before.Last + 1, "the two views are far apart");
            ShouldShowTheirColors(window, expected, after);
            var between = FirstLineWithColors(expected, before.Last + 1);
            between.Should().BeLessThan(after.First);
            ShouldNotBeColored(window, expected, between);
        });

    [Fact]
    public Task TokenizesTheRestWhenIdle() => WithWindow(Sample, async window => {
        window.Coloring.IsFullyTokenized
            .Should().BeFalse("only the lines up to the end of the view are tokenized on loading");

        await Gui.WaitUntil(() => window.Coloring.IsFullyTokenized);
    });

    [Fact]
    public Task TellsWhenEveryLineIsTokenizedAfterLoading() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), async window => {
            window.Coloring.LoadTokenizedIn.Should().BeNull("the lines past the view are tokenized when idle");

            await Gui.WaitUntil(() => window.Coloring.IsFullyTokenized);

            window.Coloring.LoadTokenizedIn.Should().NotBeNull().And.BeGreaterThan(window.Coloring.LastColoring.Total);
        });

    [Fact]
    public Task TellsAtOnceWhenTheViewHoldsEveryLine() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, 20), window => {
            window.Coloring.IsFullyTokenized.Should().BeTrue();
            window.Coloring.LoadTokenizedIn
                .Should().NotBeNull().And.BeGreaterThanOrEqualTo(window.Coloring.LastColoring.Total);
        });

    [Fact]
    public Task TellsWhereTheTimeOfLoadingWent() => WithWindow(Sample, window => {
        var times = window.Coloring.LastColoring;

        times.Reading.Should().BePositive("finding the lines takes time");
        times.Tokenizing.Should().BePositive("the lines in view were tokenized");
        times.Applying.Should().BePositive("the default color and the runs were set");
        times.RunCount.Should().Be(window.Coloring.AppliedRunCount);
        times.RetokenizedLineCount.Should().Be(0);
        times.Total.Should().BeGreaterThanOrEqualTo(times.Reading + times.Tokenizing + times.Applying);
    });

    [Fact]
    public Task TellsWhereTheTimeOfAKeystrokeWent() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), window => {
            var editor = window.Editor;
            var position = editor.Value.IndexOf("var total = 0m;", StringComparison.Ordinal) + "var tot".Length;
            editor.SetSelection(position, position);
            window.Coloring.ColorVisibleLines();

            editor.WriteText("x");

            var times = window.Coloring.LastColoring;
            times.Reading.Should().BePositive("the text was read and compared");
            times.Tokenizing.Should().BePositive("the line was tokenized again");
            times.Applying.Should().BePositive("the typed character was colored");
            times.RunCount.Should().Be(1);
            times.RetokenizedLineCount.Should().Be(1, "a letter in a word changes no state");
            times.Total.Should().BeGreaterThanOrEqualTo(times.Reading + times.Tokenizing + times.Applying);
        });

    [Fact]
    public Task TellsHowManyLinesAnOpenedCommentTokenizedAgain() =>
        WithWindow(WithoutBlockComments, async window => {
            await Gui.WaitUntil(() => window.Coloring.IsFullyTokenized);
            const int CommentLine = 3;

            Type(window.Editor, Expected(window.Editor).GetLineStart(CommentLine), "/*");

            window.Coloring.LastColoring.RetokenizedLineCount
                .Should().Be(LineCount - CommentLine, "the comment runs to the end");
        });

    [Fact]
    public Task TellsWhatALookAtTheViewSet() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), window => {
            var coloring = window.Coloring;
            var afterLoading = coloring.LastColoring;
            window.Editor.ShowPosition(window.Editor.LastPosition);

            var times = coloring.ColorVisibleLines();

            times.RunCount.Should().BePositive("lines came into view");
            times.Reading.Should().Be(TimeSpan.Zero, "a look at the view reads no text");
            times.Tokenizing.Should().BePositive();
            times.Applying.Should().BePositive();
            coloring.LastColoring.Should().Be(times);

            var again = coloring.ColorVisibleLines();

            again.RunCount.Should().Be(0, "the lines in view are colored already");
            coloring.LastColoring.Should().Be(times, "a look that set nothing doesn't count");
            afterLoading.Should().NotBe(times);
        });

    [Fact]
    public Task LoadingSetsOnlyTheColorsOtherThanTheDefault() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), window => {
            var lines = ColoredLines(window);
            var runs = Expected(window.Editor).GetRuns(lines.First, lines.Last);

            window.Coloring.AppliedRunCount.Should().Be(runs.Count(run => run.Color != LightPlus.DefaultForeground));
        });

    [Fact]
    public Task NeverSetsAColorTheTextAlreadyShows() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), async window => {
            var expected = Expected(window.Editor);
            var coloring = window.Coloring;
            var afterLoading = coloring.AppliedRunCount;
            afterLoading.Should().BePositive();

            coloring.ColorVisibleLines();
            coloring.AppliedRunCount.Should().Be(afterLoading, "the lines in view are colored already");

            await ScrollToAndWait(window, expected, window.Editor.LastPosition);
            var afterScrolling = coloring.AppliedRunCount;
            afterScrolling.Should().BeGreaterThan(afterLoading);

            await ScrollToAndWait(window, expected, 0);
            coloring.ColorVisibleLines();
            coloring.AppliedRunCount.Should().Be(afterScrolling, "scrolling back shows lines colored already");
        });

    [Fact]
    public Task TypingACharacterInsideAWordColorsOnlyThatCharacter() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), window => {
            var editor = window.Editor;
            var position = editor.Value.IndexOf("var total = 0m;", StringComparison.Ordinal) + "var tot".Length;
            // From the text: wxWidgets' line and position conversions ask RichEdit's EM_LINEINDEX,
            // which gives -1 for a line not laid out yet, the first time (docs/spikes/coloring.md).
            var line = editor.Value.AsSpan(0, position).Count('\n');
            // Placing the insertion point may scroll it into view, bringing lines into the margin.
            editor.SetSelection(position, position);
            window.Coloring.ColorVisibleLines();
            ColoredLines(window).Contains(line).Should().BeTrue("the line is in view");
            var before = window.Coloring.AppliedRunCount;

            editor.WriteText("x");

            window.Coloring.AppliedRunCount.Should().Be(before + 1, "only the typed character's color was unknown");
            ShouldShowTheirColors(window, Expected(editor), new LineRange(line, line));
        });

    // Comparing the texts puts the typed "=" after the "=" that was there, but RichEdit inserted it
    // before, after the space, and gave it the space's format: the variable's color, since blanks
    // join the run before them. The controller must color it all the same.
    [Fact]
    public Task TypingACharacterEqualToTheOneAfterItColorsTheTypedOne() =>
        WithWindow("class C {\n    void M() {\n        x = 1;\n    }\n}", window => {
            var editor = window.Editor;
            var position = editor.Value.IndexOf("x = 1", StringComparison.Ordinal) + "x ".Length;
            var expected = Expected(editor);
            var space = position - 1;
            var variable = expected.GetRuns(2, 2).First(run => run.Start <= space && space < run.Start + run.Length);
            variable.Color.Should().NotBe(LightPlus.DefaultForeground, "the space after x shows the variable's color");

            Type(editor, position, "=");

            editor.Value.Should().Contain("x == 1;");
            ShouldShowTheirColors(window, Expected(editor), new LineRange(2, 2));
        });

    [Fact]
    public Task TypingAQuoteBeforeAQuoteColorsTheTypedOne() =>
        WithWindow("class C {\n    string s = \"abc\";\n}", window => {
            var editor = window.Editor;
            var position = editor.Value.IndexOf('"', StringComparison.Ordinal);

            Type(editor, position, "\"");

            ShouldShowTheirColors(window, Expected(editor), new LineRange(1, 1));
        });

    // RichEdit gives text written over a selection one format, all of it, as a plain-text paste
    // does: here the string literal, which comparing the texts finds unchanged, takes the format
    // the selection started with.
    [Fact]
    public Task PastingOverASelectionColorsAllOfThePastedText() =>
        WithWindow("class C {\n    string s = \"red\";\n}", async window => {
            var editor = window.Editor;
            const string Selected = "string s = \"red\";";
            var start = editor.Value.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);

            editor.WriteText("string t = \"red\";");

            editor.Value.Should().Contain("string t = \"red\";");
            ShouldShowTheirColors(window, Expected(editor), new LineRange(1, 1));

            // The selection is gone: a character typed next is the only one colored.
            var position = editor.Value.IndexOf("t =", StringComparison.Ordinal) + 1;
            var before = window.Coloring.AppliedRunCount;
            Type(editor, position, "x");
            window.Coloring.AppliedRunCount.Should().Be(before + 1, "only the typed character's color was unknown");
            ShouldShowTheirColors(window, Expected(editor), new LineRange(1, 1));
        });

    [Fact]
    public Task PastingTheSameTextOverASelectionColorsItAgain() =>
        WithWindow("class C {\n    string s = \"red\";\n}", async window => {
            var editor = window.Editor;
            var text = editor.Value;
            const string Selected = "string s = \"red\";";
            var start = text.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);

            editor.WriteText(Selected);

            editor.Value.Should().Be(text, "the text is the same");
            ShouldShowTheirColors(window, Expected(editor), new LineRange(1, 1));
        });

    // Comparing the texts puts the pasted line break after the one that was there, past the
    // selection; the statement before it, which RichEdit gave one format, must be colored all the
    // same.
    [Fact]
    public Task PastingOverASelectionWithALineBreakEqualToTheOneAfterItColorsAllOfIt() =>
        WithWindow("class C {\n    string s = \"red\";\n}", async window => {
            var editor = window.Editor;
            const string Selected = "string s = \"red\";";
            var start = editor.Value.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);

            editor.WriteText(Selected + "\n");

            editor.Value.Should().Be("class C {\n    string s = \"red\";\n\n}");
            ShouldShowTheirColors(window, Expected(editor), new LineRange(1, 3));
        });

    // RichEdit's undo brings back the replaced text in the formats it had, Light+'s here, though
    // the text is the same and nothing was selected before the undo.
    [Fact]
    public Task UndoingAPasteOfTheSameTextAfterAThemeSwitchColorsItInTheNewTheme() =>
        WithWindow("class C {\n    string s = \"red\";\n}", async window => {
            var editor = window.Editor;
            var text = editor.Value;
            const string Selected = "string s = \"red\";";
            var start = text.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);
            editor.WriteText(Selected);
            window.IsDarkTheme = true;
            ShouldShowTheirColors(window, Expected(editor, DarkPlus), new LineRange(0, 2));

            editor.Undo();
            await WaitForIdle(editor);

            editor.Value.Should().Be(text, "the text is the same");
            ShouldShowTheirColors(window, Expected(editor, DarkPlus), new LineRange(0, 2));
        });

    // The undo brings back all of the replaced lines in the formats they had when they were
    // replaced, never colored then, though comparing the texts finds only the first character
    // changed; the redo brings back the pasted lines as they were when undone.
    [Fact]
    public Task UndoingAndRedoingAReplacementColorsAllOfTheTextItBringsBack() =>
        WithWindow(Sample, async window => {
            var editor = window.Editor;
            var text = editor.Value;
            var original = Expected(editor);
            var first = FirstLineWithColors(original, ColoredLines(window).Last + 20);
            var last = first + 10;
            ShouldNotBeColored(window, original, first);
            var start = original.GetLineStart(first);
            var end = original.GetLineStart(last + 1) - 1;
            editor.SetSelection(start, end);
            editor.WriteText("x" + text[start..end]);
            await ScrollToAndWait(window, Expected(editor), start);
            ShouldShowTheirColors(window, Expected(editor), new LineRange(first, last));

            editor.Undo();
            editor.ShowPosition(start);
            await WaitForIdle(editor);

            editor.Value.Should().Be(text);
            ShouldShowTheirColors(window, original, new LineRange(first, last));

            editor.Redo();
            editor.ShowPosition(start);
            await WaitForIdle(editor);

            editor.Value.Should().Be(text[..start] + "x" + text[start..]);
            ShouldShowTheirColors(window, Expected(editor), new LineRange(first, last));
        });

    // A grammar that fails once, while an edit is applied: the controller starts over from the
    // control's text, so the edits after it are compared with what the lines hold, and colored.
    [Fact]
    public Task ColorsTheEditsAfterOneThatFailed() => WithWindow("", window => {
        var editor = window.Editor;
        window.Coloring.Dispose();
        FailingGrammar grammar = new(CSharp);
        editor.ChangeValue("class A {}\nclass B {}\nclass C {}");
        using ColoringController coloring = new(editor, grammar, LightPlus);

        grammar.FailuresLeft = 1;
        Type(editor, 0, "x");

        Gui.TakeUnhandled().Should().ContainSingle().Which.Message.Should().Be("The grammar failed.");
        grammar.FailuresLeft.Should().Be(0, "the failure was used");
        Type(editor, editor.Value.IndexOf("class B", StringComparison.Ordinal), "/*");
        Type(editor, editor.Value.Length, " // the end");
        Gui.TakeUnhandled().Should().BeEmpty();
        var expected = Expected(editor);
        foreach (var run in expected.GetRuns(0, expected.LineCount - 1)) {
            var colorizer = coloring.Colorizer;
            colorizer.GetColor(run.Start).Should().Be(run.Color, $"the run at {run.Start} starts in its color");
            colorizer.GetColor(run.Start + run.Length - 1)
                .Should().Be(run.Color, $"the run at {run.Start} ends in its color");
        }
    });

    // A controller whose first coloring fails is never handed out: nothing of it may stay
    // listening to the control.
    [Fact]
    public Task AControllerThatFailsToStartLeavesTheControlAlone() => WithWindow("", async window => {
        var editor = window.Editor;
        window.Coloring.Dispose();
        editor.ChangeValue("class A {}");
        FailingGrammar grammar = new(CSharp) { FailuresLeft = Int32.MaxValue };

        var start = () => new ColoringController(editor, grammar, LightPlus);

        start.Should().Throw<InvalidOperationException>().WithMessage("The grammar failed.");
        grammar.FailuresLeft = 0;
        var asked = grammar.TokenizedLineCount;
        Type(editor, 0, "x");
        editor.Size = new Size(editor.Size.Width - 10, editor.Size.Height - 10);
        var idle = false;
        void OnIdle(object? sender, IdleEventArgs e) => idle = true;
        window.Idle += OnIdle;
        await Gui.WaitUntil(() => idle);
        window.Idle -= OnIdle;
        grammar.TokenizedLineCount.Should().Be(asked, "no edit, resize or idle time reached the failed controller");
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    [Fact]
    public Task TypingABlockCommentColorsTheLinesAfterItAsCommentAndClosingItRestoresThem() =>
        WithWindow(WithoutBlockComments, async window => {
            var editor = window.Editor;
            var original = Expected(editor);
            const int CommentLine = 3;
            var opener = original.GetLineStart(CommentLine);

            // Opening the comment colors the lines in view after it at once.
            Type(editor, opener, "/*");
            var commented = Expected(editor);
            var top = ColoredLines(window);
            commented.GetRuns(CommentLine, LineCount - 1).Should().OnlyContain(run => run.Color == Comment);
            ShouldShowTheirColors(window, commented, top);

            // The lines scrolled to afterwards are comment too.
            await ScrollToAndWait(window, commented, editor.LastPosition);
            var bottom = ColoredLines(window);
            bottom.Last.Should().Be(LineCount - 1);
            bottom.First.Should().BeGreaterThan(top.Last, "these lines weren't in view when the comment was opened");

            // Closing it restores the lines in view after it at once.
            await ScrollToAndWait(window, commented, 0);
            Type(editor, opener + 2, "*/");
            var restored = Expected(editor);
            restored.GetRuns(CommentLine + 1, LineCount - 1).Should().Equal(
                original.GetRuns(CommentLine + 1, LineCount - 1).Select(run => run with { Start = run.Start + 4 }),
                "the lines after the closed comment are as they were"
            );
            ShouldShowTheirColors(window, restored, ColoredLines(window));

            // And the lines scrolled to afterwards.
            restored.GetRuns(bottom.First, bottom.Last).Should().Contain(run => run.Color != Comment);
            await ScrollToAndWait(window, restored, editor.LastPosition);
            ShouldShowTheirColors(window, restored, bottom);
        });

    [Fact]
    public Task TypingLeavesTheUndoHistoryTheModifiedFlagAndTheSelectionToTheTyping() =>
        WithWindow(SampleSources.Build(SampleLanguage.CSharp, LineCount), window => {
            var editor = window.Editor;
            var text = editor.Value;
            editor.EmptyUndoBuffer();
            editor.DiscardEdits();
            var position = text.IndexOf("namespace", StringComparison.Ordinal);

            Type(editor, position, "/*");

            editor.InsertionPoint.Should().Be(position + 2, "coloring doesn't move the insertion point");
            editor.SelectionLength.Should().Be(0);
            editor.IsModified.Should().BeTrue("the typing modified the text");
            editor.Undo();
            editor.Value.Should().Be(text, "undo takes back the typing, and no color");
            editor.CanUndo.Should().BeFalse("the typing was all there was to undo");
        });

    [Fact]
    public Task LoadingAgainStartsOver() => WithWindow(Sample, async window => {
        await ScrollToAndWait(window, Expected(window.Editor), window.Editor.LastPosition);
        const string Small = "// a comment\nclass Small {\n    string text = \"hello\";\n}";

        window.Coloring.Load(Small);

        window.Editor.Value.Should().Be(Small);
        ShouldShowTheirColors(window, Expected(window.Editor), new LineRange(0, 3));
        Type(window.Editor, Small.IndexOf("class", StringComparison.Ordinal), "/*");
        ShouldShowTheirColors(window, Expected(window.Editor), new LineRange(0, 3));
    });

    [Fact]
    public Task DisposeStopsColoring() => WithWindow("class Sample {}", window => {
        var coloring = window.Coloring;

        coloring.Dispose();
        coloring.Dispose();

        // The control is still there, and typing raises no error.
        Type(window.Editor, 0, "/*");
        var colorizer = () => coloring.Colorizer;
        colorizer.Should().Throw<ObjectDisposedException>();
        var load = () => coloring.Load("x");
        load.Should().Throw<ObjectDisposedException>();
    });

    [Fact]
    public Task DestroyingTheWindowReleasesTheTomDocument() => Gui.Run(async () => {
        SpikeWindow window = new();
        window.Show();
        window.Coloring.Load(SampleSources.Build(SampleLanguage.CSharp, LineCount));

        window.Destroy();
        await Gui.WaitUntil(() => window.Editor.IsDisposed);

        var colorizer = () => window.Coloring.Colorizer;
        colorizer.Should().Throw<ObjectDisposedException>();
    });

    // On closing, before the control goes: not only once the control is destroyed, which
    // DestroyingTheWindowReleasesTheTomDocument covers.
    [Fact]
    public Task ClosingTheWindowReleasesTheTomDocument() => Gui.Run(async () => {
        SpikeWindow window = new();
        window.Show();
        window.Coloring.Load(SampleSources.Build(SampleLanguage.CSharp, LineCount));
        bool? releasedOnClosing = null;
        bool? editorGone = null;
        // After the window's own handler, which releases it.
        window.Closing += (_, _) => {
            try {
                _ = window.Coloring.Colorizer;
                releasedOnClosing = false;
            } catch (ObjectDisposedException) {
                releasedOnClosing = true;
            }

            editorGone = window.Editor.IsDisposed;
        };

        window.Close(force: true);
        await Gui.WaitUntil(() => window.IsDisposed);

        releasedOnClosing.Should().BeTrue("the TOM document is released while the window closes");
        editorGone.Should().BeFalse("the editor was still there then");
    });

    [Fact]
    public Task RejectsMissingOrWrongArguments() => WithWindow("", window => {
        var editor = window.Editor;
        window.Coloring.Dispose();

        Func<ColoringController> noControl = () => new ColoringController(null!, CSharp, LightPlus);
        Func<ColoringController> noGrammar = () => new ColoringController(editor, null!, LightPlus);
        Func<ColoringController> noTheme = () => new ColoringController(editor, CSharp, null!);
        noControl.Should().Throw<ArgumentNullException>();
        noGrammar.Should().Throw<ArgumentNullException>();
        noTheme.Should().Throw<ArgumentNullException>();

        using ColoringController coloring = new(editor, CSharp, LightPlus);
        ((Action)(() => coloring.Load(null!))).Should().Throw<ArgumentNullException>();
    });
}
