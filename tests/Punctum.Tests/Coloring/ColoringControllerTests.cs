using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Ui;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// The controller of a shown editor page, which colors C# in Light+, with a few hundred lines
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

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// Shows an editor page filling a frame at a fixed size, coloring C# in Light+, loads
    /// <paramref name="text"/> through its controller, runs <paramref name="body"/>, and cleans up.
    /// </summary>
    private static Task WithPage(string text, Func<EditorPage, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(ColoringControllerTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            page.SetLanguage(".cs");
            frame.ShowWithoutActivating();
            page.Coloring.Load(text);
            await body(page);
        } finally {
            frame.Destroy();
        }
    });

    private static Task WithPage(string text, Action<EditorPage> body) => WithPage(text, page => {
        body(page);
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
    private static bool ShowTheirColors(EditorPage page, LineTokenizer expected, LineRange lines) {
        TextColorizer colorizer = new(page.Editor);
        return expected.GetRuns(lines.First, lines.Last).All(run =>
            colorizer.GetColor(run.Start) == run.Color && colorizer.GetColor(run.Start + run.Length - 1) == run.Color);
    }

    private static void ShouldShowTheirColors(EditorPage page, LineTokenizer expected, LineRange lines) {
        TextColorizer colorizer = new(page.Editor);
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
    private static void ShouldNotBeColored(EditorPage page, LineTokenizer expected, int line) {
        var colored = expected.GetRuns(line, line).Where(run => run.Color != LightPlus.DefaultForeground).ToList();
        colored.Should().NotBeEmpty($"line {line} has something to color");
        colored.Should().OnlyContain(
            run => new TextColorizer(page.Editor).GetColor(run.Start) == LightPlus.DefaultForeground,
            $"line {line} isn't colored"
        );
    }

    /// <summary>The lines the controller keeps colored now.</summary>
    private static LineRange ColoredLines(EditorPage page) =>
        Viewport.WithMargin(page.Viewport.GetVisibleLines(page.Lines.LineCount), page.Lines.LineCount);

    /// <summary>The lines in view now, without the margin.</summary>
    private static LineRange VisibleLines(EditorPage page) =>
        page.Viewport.GetVisibleLines(page.Lines.LineCount);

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
    /// The insertion point goes there too: the frame may take the focus at any moment (it does
    /// when nothing else holds the foreground), and RichEdit then scrolls back to the insertion
    /// point.
    /// </remarks>
    private static async Task ScrollToAndWait(EditorPage page, LineTokenizer expected, int position) {
        page.Editor.InsertionPoint = position;
        page.Editor.ShowPosition(position);
        await Gui.WaitUntil(() => ShowTheirColors(page, expected, ColoredLines(page)));
    }

    [Fact]
    public Task ColorsTheLinesInViewAfterLoading() => WithPage(Sample, page => {
        var expected = Expected(page.Editor);
        var lines = ColoredLines(page);
        lines.First.Should().Be(0);
        lines.Last.Should().BeLessThan(LineCount - 100, "the view and its margin hold far fewer lines than the file");

        ShouldShowTheirColors(page, expected, lines);
        ShouldNotBeColored(page, expected, FirstLineWithColors(expected, lines.Last + 1));
    });

    [Fact]
    public Task SetsTheThemesDefaultColorOnLoading() => WithPage("", page => {
        // Dark+, since Light+'s default is the black the control starts with, which proves nothing.
        var editor = page.Editor;
        page.Coloring.Dispose();
        using ColoringController coloring = new(page, CSharp, DarkPlus);
        const string Text = "var sum = a + b;";

        coloring.Load(Text);

        LineTokenizer expected = new(CSharp, DarkPlus);
        expected.Load(Text);
        var plain = expected.GetRuns(0, 0).Where(run => run.Color == DarkPlus.DefaultForeground).ToList();
        plain.Should().NotBeEmpty("the operators have no color of their own");
        TextColorizer shown = new(editor);
        plain.Should().OnlyContain(run => shown.GetColor(run.Start) == DarkPlus.DefaultForeground);
        DarkPlus.DefaultForeground.Should().NotBe(LightPlus.DefaultForeground);
    });

    [Fact]
    public Task ColorsTheLinesThatComeIntoViewWhenScrolling() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), async page => {
            var expected = Expected(page.Editor);
            var before = ColoredLines(page);

            await ScrollToAndWait(page, expected, page.Editor.LastPosition);

            var after = ColoredLines(page);
            after.Last.Should().Be(LineCount - 1);
            after.First.Should().BeGreaterThan(before.Last + 1, "the two views are far apart");
            ShouldShowTheirColors(page, expected, after);
            var between = FirstLineWithColors(expected, before.Last + 1);
            between.Should().BeLessThan(after.First);
            ShouldNotBeColored(page, expected, between);
        });

    [Fact]
    public Task TokenizesTheRestWhenIdle() => WithPage(Sample, async page => {
        page.Coloring.IsFullyTokenized
            .Should().BeFalse("only the lines up to the end of the view are tokenized on loading");

        await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized);
    });

    [Fact]
    public Task TellsWhenEveryLineIsTokenizedAfterLoading() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), async page => {
            page.Coloring.LoadTokenizedIn.Should().BeNull("the lines past the view are tokenized when idle");

            await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized);

            page.Coloring.LoadTokenizedIn.Should().NotBeNull().And.BeGreaterThan(page.Coloring.LastColoring.Total);
        });

    [Fact]
    public Task TellsAtOnceWhenTheViewHoldsEveryLine() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, 20), page => {
            page.Coloring.IsFullyTokenized.Should().BeTrue();
            page.Coloring.LoadTokenizedIn
                .Should().NotBeNull().And.BeGreaterThanOrEqualTo(page.Coloring.LastColoring.Total);
        });

    // wxWidgets sends Idle after every message from another process, about 12 per arrow press while
    // a UI Automation client listens: an idle time with nothing moved looks at nothing.
    [Fact]
    public Task TheIdleCheckDoesNoWorkWhenNothingMoved() => WithPage(Sample, async page => {
        var coloring = page.Coloring;
        await WaitForIdle(page.Editor);
        var looks = coloring.IdleLookCount;
        looks.Should().BeGreaterThan(0, "the first idle time looks at the view");

        await WaitForIdle(page.Editor);
        await WaitForIdle(page.Editor);

        coloring.IdleLookCount.Should().Be(looks, "neither the selection nor the view moved");

        page.Editor.SetSelection(10, 10);
        await WaitForIdle(page.Editor);
        await WaitForIdle(page.Editor);

        coloring.IdleLookCount.Should().Be(looks + 1, "the caret moved, once");

        var expected = Expected(page.Editor);
        await ScrollToAndWait(page, expected, page.Editor.LastPosition);

        coloring.IdleLookCount.Should().BeGreaterThan(looks + 1, "the view moved");
    });

    [Fact]
    public Task TellsWhereTheTimeOfLoadingWent() => WithPage(Sample, page => {
        var times = page.Coloring.LastColoring;

        times.Reading.Should().BePositive("finding the lines takes time");
        times.Tokenizing.Should().BePositive("the lines in view were tokenized");
        times.Applying.Should().BePositive("the default color and the runs were set");
        times.RunCount.Should().Be(page.Coloring.AppliedRunCount);
        times.RetokenizedLineCount.Should().Be(0);
        times.Total.Should().BeGreaterThanOrEqualTo(times.Reading + times.Tokenizing + times.Applying);
    });

    [Fact]
    public Task TellsWhereTheTimeOfAKeystrokeWent() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), page => {
            var editor = page.Editor;
            var position = editor.Value.IndexOf("var total = 0m;", StringComparison.Ordinal) + "var tot".Length;
            editor.SetSelection(position, position);
            page.Coloring.ColorVisibleLines();

            editor.WriteText("x");

            var times = page.Coloring.LastColoring;
            times.Reading.Should().BePositive("the text was read and compared");
            times.Tokenizing.Should().BePositive("the line was tokenized again");
            times.Applying.Should().BePositive("the typed character was colored");
            times.RunCount.Should().Be(1);
            times.RetokenizedLineCount.Should().Be(1, "a letter in a word changes no state");
            times.Total.Should().BeGreaterThanOrEqualTo(times.Reading + times.Tokenizing + times.Applying);
        });

    [Fact]
    public Task TellsHowManyLinesAnOpenedCommentTokenizedAgain() =>
        WithPage(WithoutBlockComments, async page => {
            await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized);
            const int CommentLine = 3;
            var visible = VisibleLines(page);

            Type(page.Editor, Expected(page.Editor).GetLineStart(CommentLine), "/*");

            page.Coloring.LastColoring.RetokenizedLineCount.Should().Be(
                visible.Last - CommentLine + 1,
                "the comment runs to the end, but only the lines through the view are tokenized again at once"
            );
        });

    // The lines after the view, the margin included, are tokenized again in 8 ms steps while idle,
    // and keep the colors they show until then, rather than flicker to the default color
    // (docs/spikes/coloring.md, "Typing /* and the option for Phase 1").
    [Fact]
    public Task TypingABlockCommentTokenizesOnlyThroughTheViewAtOnceAndTheRestWhenIdle() =>
        WithPage(WithoutBlockComments, async page => {
            await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized);
            var editor = page.Editor;
            var original = Expected(editor);
            const int CommentLine = 3;
            var visible = VisibleLines(page);
            var margin = ColoredLines(page);
            margin.Last.Should().BeGreaterThan(visible.Last, "the margin goes on past the view");
            var afterView = original.GetRuns(visible.Last + 1, margin.Last)
                .Where(run => run.Color != Comment).ToList();
            afterView.Should().NotBeEmpty("the margin has code to color as comment");

            Type(editor, original.GetLineStart(CommentLine), "/*");

            var commented = Expected(editor);
            page.Coloring.IsFullyTokenized.Should().BeFalse("the lines after the view are tokenized again when idle");
            ShouldShowTheirColors(page, commented, new LineRange(CommentLine, visible.Last));
            TextColorizer colorizer = new(editor);
            foreach (var run in afterView) {
                colorizer.GetColor(run.Start + 2)
                    .Should().Be(run.Color, $"the run at {run.Start} still shows its color until it's tokenized again");
            }

            await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized && ShowTheirColors(page, commented, margin));
        });

    // A scroll asks for the lines it brings into view, which are tokenized at once even while the
    // idle time hasn't got to them since an edit: the end of the file shows the comment closed just
    // before, not the colors of the comment it was in.
    [Fact]
    public Task AnEditFollowedAtOnceByAScrollToTheEndColorsTheEndRight() =>
        WithPage(WithoutBlockComments, async page => {
            await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized);
            var editor = page.Editor;
            const int CommentLine = 3;
            var opener = Expected(editor).GetLineStart(CommentLine);
            var top = ColoredLines(page);
            Type(editor, opener, "/*");
            var commented = Expected(editor);

            // Scrolled to the end before the idle time after the edit, as the idle time's look does.
            editor.InsertionPoint = editor.LastPosition;
            editor.ShowPosition(editor.LastPosition);
            page.Coloring.ColorVisibleLines();

            var bottom = ColoredLines(page);
            bottom.Last.Should().Be(LineCount - 1);
            bottom.First.Should().BeGreaterThan(top.Last, "these lines were far from the view at the edit");
            commented.GetRuns(bottom.First, bottom.Last).Should().OnlyContain(run => run.Color == Comment);
            ShouldShowTheirColors(page, commented, bottom);

            // Closed again with every line tokenized as comment, then scrolled to the end at once.
            await Gui.WaitUntil(() => page.Coloring.IsFullyTokenized);
            await ScrollToAndWait(page, commented, 0);
            Type(editor, opener + 2, "*/");
            var restored = Expected(editor);
            page.Coloring.IsFullyTokenized.Should().BeFalse("the lines after the view are tokenized again later");
            editor.InsertionPoint = editor.LastPosition;
            editor.ShowPosition(editor.LastPosition);
            page.Coloring.ColorVisibleLines();

            restored.GetRuns(bottom.First, bottom.Last).Should().Contain(run => run.Color != Comment);
            ShouldShowTheirColors(page, restored, ColoredLines(page));
        });

    [Fact]
    public Task TellsWhatALookAtTheViewSet() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), page => {
            var coloring = page.Coloring;
            var afterLoading = coloring.LastColoring;
            page.Editor.ShowPosition(page.Editor.LastPosition);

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
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), page => {
            var lines = ColoredLines(page);
            var runs = Expected(page.Editor).GetRuns(lines.First, lines.Last);

            page.Coloring.AppliedRunCount.Should().Be(runs.Count(run => run.Color != LightPlus.DefaultForeground));
        });

    [Fact]
    public Task NeverSetsAColorTheTextAlreadyShows() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), async page => {
            var expected = Expected(page.Editor);
            var coloring = page.Coloring;
            var afterLoading = coloring.AppliedRunCount;
            afterLoading.Should().BePositive();

            coloring.ColorVisibleLines();
            coloring.AppliedRunCount.Should().Be(afterLoading, "the lines in view are colored already");

            await ScrollToAndWait(page, expected, page.Editor.LastPosition);
            var afterScrolling = coloring.AppliedRunCount;
            afterScrolling.Should().BeGreaterThan(afterLoading);

            await ScrollToAndWait(page, expected, 0);
            coloring.ColorVisibleLines();
            coloring.AppliedRunCount.Should().Be(afterScrolling, "scrolling back shows lines colored already");
        });

    [Fact]
    public Task TypingACharacterInsideAWordColorsOnlyThatCharacter() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), page => {
            var editor = page.Editor;
            var position = editor.Value.IndexOf("var total = 0m;", StringComparison.Ordinal) + "var tot".Length;
            // From the text: wxWidgets' line and position conversions ask RichEdit's EM_LINEINDEX,
            // which gives -1 for a line not laid out yet, the first time (docs/spikes/coloring.md).
            var line = editor.Value.AsSpan(0, position).Count('\n');
            // Placing the insertion point may scroll it into view, bringing lines into the margin.
            editor.SetSelection(position, position);
            page.Coloring.ColorVisibleLines();
            ColoredLines(page).Contains(line).Should().BeTrue("the line is in view");
            var before = page.Coloring.AppliedRunCount;

            editor.WriteText("x");

            page.Coloring.AppliedRunCount.Should().Be(before + 1, "only the typed character's color was unknown");
            ShouldShowTheirColors(page, Expected(editor), new LineRange(line, line));
        });

    // Comparing the texts puts the typed "=" after the "=" that was there, but RichEdit inserted it
    // before, after the space, and gave it the space's format: the variable's color, since blanks
    // join the run before them. The controller must color it all the same.
    [Fact]
    public Task TypingACharacterEqualToTheOneAfterItColorsTheTypedOne() =>
        WithPage("class C {\n    void M() {\n        x = 1;\n    }\n}", page => {
            var editor = page.Editor;
            var position = editor.Value.IndexOf("x = 1", StringComparison.Ordinal) + "x ".Length;
            var expected = Expected(editor);
            var space = position - 1;
            var variable = expected.GetRuns(2, 2).First(run => run.Start <= space && space < run.Start + run.Length);
            variable.Color.Should().NotBe(LightPlus.DefaultForeground, "the space after x shows the variable's color");

            Type(editor, position, "=");

            editor.Value.Should().Contain("x == 1;");
            ShouldShowTheirColors(page, Expected(editor), new LineRange(2, 2));
        });

    [Fact]
    public Task TypingAQuoteBeforeAQuoteColorsTheTypedOne() =>
        WithPage("class C {\n    string s = \"abc\";\n}", page => {
            var editor = page.Editor;
            var position = editor.Value.IndexOf('"', StringComparison.Ordinal);

            Type(editor, position, "\"");

            ShouldShowTheirColors(page, Expected(editor), new LineRange(1, 1));
        });

    // RichEdit gives text written over a selection one format, all of it, as a plain-text paste
    // does: here the string literal, which comparing the texts finds unchanged, takes the format
    // the selection started with.
    [Fact]
    public Task PastingOverASelectionColorsAllOfThePastedText() =>
        WithPage("class C {\n    string s = \"red\";\n}", async page => {
            var editor = page.Editor;
            const string Selected = "string s = \"red\";";
            var start = editor.Value.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);

            editor.WriteText("string t = \"red\";");

            editor.Value.Should().Contain("string t = \"red\";");
            ShouldShowTheirColors(page, Expected(editor), new LineRange(1, 1));

            // The selection is gone: a character typed next is the only one colored.
            var position = editor.Value.IndexOf("t =", StringComparison.Ordinal) + 1;
            var before = page.Coloring.AppliedRunCount;
            Type(editor, position, "x");
            page.Coloring.AppliedRunCount.Should().Be(before + 1, "only the typed character's color was unknown");
            ShouldShowTheirColors(page, Expected(editor), new LineRange(1, 1));
        });

    [Fact]
    public Task PastingTheSameTextOverASelectionColorsItAgain() =>
        WithPage("class C {\n    string s = \"red\";\n}", async page => {
            var editor = page.Editor;
            var text = editor.Value;
            const string Selected = "string s = \"red\";";
            var start = text.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);

            editor.WriteText(Selected);

            editor.Value.Should().Be(text, "the text is the same");
            ShouldShowTheirColors(page, Expected(editor), new LineRange(1, 1));
        });

    // Comparing the texts puts the pasted line break after the one that was there, past the
    // selection; the statement before it, which RichEdit gave one format, must be colored all the
    // same.
    [Fact]
    public Task PastingOverASelectionWithALineBreakEqualToTheOneAfterItColorsAllOfIt() =>
        WithPage("class C {\n    string s = \"red\";\n}", async page => {
            var editor = page.Editor;
            const string Selected = "string s = \"red\";";
            var start = editor.Value.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);

            editor.WriteText(Selected + "\n");

            editor.Value.Should().Be("class C {\n    string s = \"red\";\n\n}");
            ShouldShowTheirColors(page, Expected(editor), new LineRange(1, 3));
        });

    /// <summary>
    /// Undoes the last edit through the page, as Edit, Undo does, which raises it as an undo for
    /// sure, or through the control alone, as an undo reached some other way, taken for one by its
    /// redo.
    /// </summary>
    private static void Undo(EditorPage page, bool isThroughPage) {
        if (isThroughPage) {
            page.Undo().Should().BeTrue();
        } else {
            page.Editor.Undo();
        }
    }

    /// <summary>Redoes, as <see cref="Undo"/> undoes.</summary>
    private static void Redo(EditorPage page, bool isThroughPage) {
        if (isThroughPage) {
            page.Redo().Should().BeTrue();
        } else {
            page.Editor.Redo();
        }
    }

    // RichEdit's undo brings back the replaced text in the formats it had, Light+'s here, though
    // the text is the same and nothing was selected before the undo. Edit, Undo goes through the
    // page; an undo reached some other way, if one remains, is guessed from what there is to redo.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task UndoingAPasteOfTheSameTextAfterAThemeSwitchColorsItInTheNewTheme(bool isThroughPage) =>
        WithPage("class C {\n    string s = \"red\";\n}", async page => {
            var editor = page.Editor;
            var text = editor.Value;
            const string Selected = "string s = \"red\";";
            var start = text.IndexOf(Selected, StringComparison.Ordinal);
            await SelectAndWaitForIdle(editor, start, start + Selected.Length);
            editor.WriteText(Selected);
            page.Theme = DarkPlus;
            ShouldShowTheirColors(page, Expected(editor, DarkPlus), new LineRange(0, 2));

            Undo(page, isThroughPage);
            await WaitForIdle(editor);

            editor.Value.Should().Be(text, "the text is the same");
            ShouldShowTheirColors(page, Expected(editor, DarkPlus), new LineRange(0, 2));
        });

    // The undo brings back all of the replaced lines in the formats they had when they were
    // replaced, never colored then, though comparing the texts finds only the first character
    // changed; the redo brings back the pasted lines as they were when undone.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task UndoingAndRedoingAReplacementColorsAllOfTheTextItBringsBack(bool isThroughPage) =>
        WithPage(Sample, async page => {
            var editor = page.Editor;
            var text = editor.Value;
            var original = Expected(editor);
            var first = FirstLineWithColors(original, ColoredLines(page).Last + 20);
            var last = first + 10;
            ShouldNotBeColored(page, original, first);
            var start = original.GetLineStart(first);
            var end = original.GetLineStart(last + 1) - 1;
            editor.SetSelection(start, end);
            editor.WriteText("x" + text[start..end]);
            await ScrollToAndWait(page, Expected(editor), start);
            ShouldShowTheirColors(page, Expected(editor), new LineRange(first, last));

            Undo(page, isThroughPage);
            editor.ShowPosition(start);
            await WaitForIdle(editor);

            editor.Value.Should().Be(text);
            ShouldShowTheirColors(page, original, new LineRange(first, last));

            Redo(page, isThroughPage);
            editor.ShowPosition(start);
            await WaitForIdle(editor);

            editor.Value.Should().Be(text[..start] + "x" + text[start..]);
            ShouldShowTheirColors(page, Expected(editor), new LineRange(first, last));
        });

    // A grammar that fails once, while an edit is applied: the controller starts over from the
    // control's text, so the edits after it are compared with what the lines hold, and colored.
    [Fact]
    public Task ColorsTheEditsAfterOneThatFailed() => WithPage("", page => {
        var editor = page.Editor;
        page.Coloring.Dispose();
        FailingGrammar grammar = new(CSharp);
        page.SetText("class A {}\nclass B {}\nclass C {}");
        using ColoringController coloring = new(page, grammar, LightPlus);

        grammar.FailuresLeft = 1;
        Type(editor, 0, "x");

        Gui.TakeUnhandled().Should().ContainSingle().Which.Message.Should().Be("The grammar failed.");
        grammar.FailuresLeft.Should().Be(0, "the failure was used");
        Type(editor, editor.Value.IndexOf("class B", StringComparison.Ordinal), "/*");
        Type(editor, editor.Value.Length, " // the end");
        Gui.TakeUnhandled().Should().BeEmpty();
        var expected = Expected(editor);
        TextColorizer colorizer = new(editor);
        foreach (var run in expected.GetRuns(0, expected.LineCount - 1)) {
            colorizer.GetColor(run.Start).Should().Be(run.Color, $"the run at {run.Start} starts in its color");
            colorizer.GetColor(run.Start + run.Length - 1)
                .Should().Be(run.Color, $"the run at {run.Start} ends in its color");
        }
    });

    // A controller whose first coloring fails is never handed out: nothing of it may stay
    // listening to the control.
    [Fact]
    public Task AControllerThatFailsToStartLeavesTheControlAlone() => WithPage("", async page => {
        var editor = page.Editor;
        page.Coloring.Dispose();
        page.SetText("class A {}");
        FailingGrammar grammar = new(CSharp) { FailuresLeft = Int32.MaxValue };

        var start = () => new ColoringController(page, grammar, LightPlus);

        start.Should().Throw<InvalidOperationException>().WithMessage("The grammar failed.");
        grammar.FailuresLeft = 0;
        var asked = grammar.TokenizedLineCount;
        Type(editor, 0, "x");
        editor.Size = new Size(editor.Size.Width - 10, editor.Size.Height - 10);
        var idle = false;
        void OnIdle(object? sender, IdleEventArgs e) => idle = true;
        page.Idle += OnIdle;
        await Gui.WaitUntil(() => idle);
        page.Idle -= OnIdle;
        grammar.TokenizedLineCount.Should().Be(asked, "no edit, resize or idle time reached the failed controller");
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    [Fact]
    public Task TypingABlockCommentColorsTheLinesAfterItAsCommentAndClosingItRestoresThem() =>
        WithPage(WithoutBlockComments, async page => {
            var editor = page.Editor;
            var original = Expected(editor);
            const int CommentLine = 3;
            var opener = original.GetLineStart(CommentLine);

            // Opening the comment colors the lines in view after it at once, and the margin once idle.
            Type(editor, opener, "/*");
            var commented = Expected(editor);
            var top = ColoredLines(page);
            commented.GetRuns(CommentLine, LineCount - 1).Should().OnlyContain(run => run.Color == Comment);
            ShouldShowTheirColors(page, commented, VisibleLines(page));
            await Gui.WaitUntil(() => ShowTheirColors(page, commented, top));

            // The lines scrolled to afterwards are comment too.
            await ScrollToAndWait(page, commented, editor.LastPosition);
            var bottom = ColoredLines(page);
            bottom.Last.Should().Be(LineCount - 1);
            bottom.First.Should().BeGreaterThan(top.Last, "these lines weren't in view when the comment was opened");

            // Closing it restores the lines in view after it at once, and the margin once idle.
            await ScrollToAndWait(page, commented, 0);
            Type(editor, opener + 2, "*/");
            var restored = Expected(editor);
            restored.GetRuns(CommentLine + 1, LineCount - 1).Should().Equal(
                original.GetRuns(CommentLine + 1, LineCount - 1).Select(run => run with { Start = run.Start + 4 }),
                "the lines after the closed comment are as they were"
            );
            ShouldShowTheirColors(page, restored, VisibleLines(page));
            await Gui.WaitUntil(() => ShowTheirColors(page, restored, ColoredLines(page)));

            // And the lines scrolled to afterwards.
            restored.GetRuns(bottom.First, bottom.Last).Should().Contain(run => run.Color != Comment);
            await ScrollToAndWait(page, restored, editor.LastPosition);
            ShouldShowTheirColors(page, restored, bottom);
        });

    [Fact]
    public Task TypingLeavesTheUndoHistoryTheModifiedFlagAndTheSelectionToTheTyping() =>
        WithPage(SampleSources.Build(SampleLanguage.CSharp, LineCount), page => {
            var editor = page.Editor;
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
    public Task LoadingAgainStartsOver() => WithPage(Sample, async page => {
        await ScrollToAndWait(page, Expected(page.Editor), page.Editor.LastPosition);
        const string Small = "// a comment\nclass Small {\n    string text = \"hello\";\n}";

        page.Coloring.Load(Small);

        page.Editor.Value.Should().Be(Small);
        ShouldShowTheirColors(page, Expected(page.Editor), new LineRange(0, 3));
        Type(page.Editor, Small.IndexOf("class", StringComparison.Ordinal), "/*");
        ShouldShowTheirColors(page, Expected(page.Editor), new LineRange(0, 3));
    });

    [Fact]
    public Task DisposeStopsColoring() => WithPage("class Sample {}", page => {
        var coloring = page.Coloring;

        coloring.Dispose();
        coloring.Dispose();

        // The control is still there, and typing raises no error, nor colors: the comment opened
        // keeps the keyword's color, which RichEdit gave it.
        Type(page.Editor, 0, "/*");
        new TextColorizer(page.Editor).GetColor(0).Should().NotBe(Comment, "no controller colored the comment");
        var load = () => coloring.Load("x");
        load.Should().Throw<ObjectDisposedException>();
        var color = () => coloring.ColorVisibleLines();
        color.Should().Throw<ObjectDisposedException>();
    });

    [Fact]
    public Task RejectsMissingOrWrongArguments() => WithPage("", page => {
        var editor = page.Editor;
        page.Coloring.Dispose();

        Func<ColoringController> noPage = () => new ColoringController(null!, CSharp, LightPlus);
        Func<ColoringController> noGrammar = () => new ColoringController(page, null!, LightPlus);
        Func<ColoringController> noTheme = () => new ColoringController(page, CSharp, null!);
        noPage.Should().Throw<ArgumentNullException>();
        noGrammar.Should().Throw<ArgumentNullException>();
        noTheme.Should().Throw<ArgumentNullException>();

        using ColoringController coloring = new(page, CSharp, LightPlus);
        ((Action)(() => coloring.Load(null!))).Should().Throw<ArgumentNullException>();
    });
}
