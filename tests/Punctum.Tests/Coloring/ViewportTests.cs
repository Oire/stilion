using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Tests.Ui;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using InteropMethods = Oire.Punctum.Interop.NativeMethods;

namespace Oire.Punctum.Tests.Coloring;

public sealed class ViewportTests {
    private const int LineCount = 300;

    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>
    /// Shows a main window holding <paramref name="text"/> as C#, runs <paramref name="body"/> with
    /// its page and the page's viewport, and cleans up.
    /// </summary>
    private static Task WithViewport(string text, Func<EditorPage, Viewport, Task> body) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            window.ShowWithoutActivating();
            window.Page.SetLanguage(".cs");
            window.Coloring.Load(text);
            await body(window.Page, window.Page.Viewport);
        } finally {
            window.Destroy();
        }
    });

    /// <summary>
    /// The C# sample, with a comment long enough to wrap in the window at the end of every third
    /// line, so wrapped, a text line takes several display lines.
    /// </summary>
    private static string WithLongComments(string text) {
        var comment = " // " + String.Join(" ", Enumerable.Range(0, 40).Select(word => $"word{word}"));
        return String.Join('\n', text.Split('\n').Select((line, index) => index % 3 == 0 ? line + comment : line));
    }

    /// <summary>How many display lines RichEdit has (<c>EM_GETLINECOUNT</c>), wrapped lines and soft breaks counted.</summary>
    private static int DisplayLineCount(TextCtrl editor) =>
        (int)InteropMethods.SendMessage(editor.NativeHandle, RichEdit.EmGetLineCount, 0, 0);

    /// <summary>The first display line in view (<c>EM_GETFIRSTVISIBLELINE</c>).</summary>
    private static int FirstVisibleDisplayLine(TextCtrl editor) =>
        (int)InteropMethods.SendMessage(editor.NativeHandle, RichEdit.EmGetFirstVisibleLine, 0, 0);

    /// <summary>
    /// Whether every run of the text lines from <paramref name="first"/> to <paramref name="last"/>
    /// that isn't in the default color shows its color: coloring reached those lines.
    /// </summary>
    private static bool AreColored(EditorPage page, int first, int last) {
        LineTokenizer tokenizer = new(CSharp, LightPlus);
        tokenizer.Load(page.Editor.Value);
        TextColorizer colorizer = new(page.Editor);
        var runs = tokenizer.GetRuns(first, last).Where(run => run.Color != LightPlus.DefaultForeground).ToList();
        runs.Should().NotBeEmpty("the lines have something to color");
        return runs.All(run => colorizer.GetColor(run.Start) == run.Color);
    }

    [Fact]
    public Task AfterLoadingTheViewStartsAtTheFirstLine() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), (_, viewport) => {
            viewport.FirstVisibleLine.Should().Be(0);
            viewport.LastVisibleLine
                .Should().BeInRange(10, LineCount - 2, "the window shows more than a few lines and fewer than all");
            Viewport.WithMargin(viewport.GetVisibleLines(LineCount), LineCount).Should().Be(new LineRange(0, viewport.LastVisibleLine + Viewport.Margin));
            return Task.CompletedTask;
        });

    [Fact]
    public Task AfterScrollingTheViewMovesWithIt() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), async (page, viewport) => {
            var shown = viewport.LastVisibleLine - viewport.FirstVisibleLine;

            // wxWidgets scrolls the line of the position to the top of the view.
            page.Editor.ShowPosition(page.Lines.GetLineStart(150));
            await Gui.WaitUntil(() => viewport.FirstVisibleLine == 150);

            viewport.LastVisibleLine.Should().BeCloseTo(150 + shown, 1, "as many lines are in view as before");
            Viewport.WithMargin(viewport.GetVisibleLines(LineCount), LineCount).Should().Be(
                new LineRange(150 - Viewport.Margin, viewport.LastVisibleLine + Viewport.Margin)
            );
        });

    [Fact]
    public Task AfterScrollingToTheEndTheViewEndsAtTheLastLine() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), async (page, viewport) => {
            page.Editor.ShowPosition(page.Editor.LastPosition);
            await Gui.WaitUntil(() => viewport.LastVisibleLine == LineCount - 1);

            viewport.FirstVisibleLine.Should().BeGreaterThan(LineCount / 2);
            Viewport.WithMargin(viewport.GetVisibleLines(LineCount), LineCount)
                .Should().Be(new LineRange(viewport.FirstVisibleLine - Viewport.Margin, LineCount - 1));
        });

    [Fact]
    public Task ScrollToLinePutsTheLineAtTheTop() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), async (page, viewport) => {
            var selectionStart = page.Editor.SelectionStart;

            viewport.ScrollToLine(120);
            await Gui.WaitUntil(() => viewport.FirstVisibleLine == 120);
            viewport.ScrollToLine(40);
            await Gui.WaitUntil(() => viewport.FirstVisibleLine == 40);

            page.Editor.SelectionStart.Should().Be(selectionStart, "scrolling leaves the selection alone");
        });

    // RichEdit counts each wrapped piece of a line as a line of its own; the viewport counts the
    // text's lines, and the lines in view are colored.
    [Fact]
    public Task WithWordWrapOnTheViewCountsTextLinesAndItsLinesAreColored() =>
        WithViewport(WithLongComments(SampleSources.Build(SampleLanguage.CSharp, LineCount)), async (page, viewport) => {
            page.IsWordWrapped = true;
            DisplayLineCount(page.Editor).Should().BeGreaterThan(LineCount + 50, "every third line wraps");

            // The insertion point goes there too: the window may take the focus at any moment, and
            // RichEdit then scrolls back to the insertion point.
            page.Editor.InsertionPoint = page.Lines.GetLineStart(150);
            viewport.ScrollToLine(150);
            await Gui.WaitUntil(() => viewport.FirstVisibleLine == 150);

            FirstVisibleDisplayLine(page.Editor).Should().BeGreaterThan(150 + 25, "the lines above wrap too");
            var last = viewport.LastVisibleLine;
            last.Should().BeInRange(151, 150 + 40);
            Viewport.WithMargin(viewport.GetVisibleLines(LineCount), LineCount).Should().Be(new LineRange(150 - Viewport.Margin, last + Viewport.Margin));
            await Gui.WaitUntil(() => AreColored(page, 150, last));
        });

    // A soft line break (VT) ends a display line in RichEdit, not a text line: 120 of them above the
    // view would put RichEdit's lines 120 ahead, past the margin.
    [Fact]
    public Task WithSoftBreaksAboveTheViewItsLinesAreColored() {
        var lines = SampleSources.Build(SampleLanguage.CSharp, LineCount).Split('\n');
        var text = String.Join('\n', lines.Select((line, index) => index < 120 ? line + " // soft\vbreak" : line));

        return WithViewport(text, async (page, viewport) => {
            page.Lines.LineCount.Should().Be(LineCount);
            DisplayLineCount(page.Editor).Should().Be(LineCount + 120);

            // The insertion point goes there too, as above.
            page.Editor.InsertionPoint = page.Lines.GetLineStart(150);
            page.Editor.ShowPosition(page.Lines.GetLineStart(150));
            await Gui.WaitUntil(() => viewport.FirstVisibleLine == 150);

            FirstVisibleDisplayLine(page.Editor).Should().Be(270);
            var last = viewport.LastVisibleLine;
            Viewport.WithMargin(viewport.GetVisibleLines(LineCount), LineCount).Should().Be(new LineRange(150 - Viewport.Margin, last + Viewport.Margin));
            await Gui.WaitUntil(() => AreColored(page, 150, last));
        });
    }

    [Fact]
    public Task AShortTextEndsAboveTheBottom() => WithViewport("one\ntwo\nthree", (_, viewport) => {
        viewport.FirstVisibleLine.Should().Be(0);
        viewport.LastVisibleLine.Should().Be(2);
        Viewport.WithMargin(viewport.GetVisibleLines(3), 3).Should().Be(new LineRange(0, 2));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnEmptyTextHasOneLine() => WithViewport("", (_, viewport) => {
        viewport.LastVisibleLine.Should().Be(0);
        Viewport.WithMargin(viewport.GetVisibleLines(1), 1).Should().Be(new LineRange(0, 0));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheLinesToColorStayInsideTheDocument() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), (_, viewport) => {
            // As when the control holds more lines than the tokenizer knows of, briefly.
            Viewport.WithMargin(viewport.GetVisibleLines(5), 5).Should().Be(new LineRange(0, 4));

            var noLines = () => viewport.GetVisibleLines(0);
            noLines.Should().Throw<ArgumentOutOfRangeException>();
            return Task.CompletedTask;
        });

    [Fact]
    public Task RejectsAMissingControlOrLines() => WithViewport("", (page, _) => {
        FluentActions.Invoking(() => new Viewport(null!, new LineMap(""))).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new Viewport(page.Editor, null!)).Should().Throw<ArgumentNullException>();
        return Task.CompletedTask;
    });
}
