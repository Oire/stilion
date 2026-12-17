using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Tests.Ui;
using WxKit;

namespace Oire.Punctum.Tests.Coloring;

public sealed class ViewportTests {
    private const int LineCount = 300;

    /// <summary>
    /// Shows a main window holding <paramref name="text"/> as C#, runs <paramref name="body"/>, and
    /// cleans up.
    /// </summary>
    private static Task WithViewport(string text, Func<TextCtrl, Viewport, Task> body) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            window.Show();
            window.Page.SetLanguage(".cs");
            window.Coloring.Load(text);
            await body(window.Editor, new Viewport(window.Editor));
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task AfterLoadingTheViewStartsAtTheFirstLine() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), (_, viewport) => {
            viewport.FirstVisibleLine.Should().Be(0);
            viewport.LastVisibleLine
                .Should().BeInRange(10, LineCount - 2, "the window shows more than a few lines and fewer than all");
            viewport.GetLines(LineCount).Should().Be(new LineRange(0, viewport.LastVisibleLine + Viewport.Margin));
            return Task.CompletedTask;
        });

    [Fact]
    public Task AfterScrollingTheViewMovesWithIt() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), async (editor, viewport) => {
            var shown = viewport.LastVisibleLine - viewport.FirstVisibleLine;

            // Not PositionFromColumnAndLine: RichEdit's EM_LINEINDEX gives -1 for a line it hasn't
            // laid out yet, the first time it's asked, so wxWidgets' XYToPosition does too.
            var lineStart = editor.Value.Split('\n')[..150].Sum(line => line.Length + 1);

            // wxWidgets scrolls the line of the position to the top of the view.
            editor.ShowPosition(lineStart);
            await Gui.WaitUntil(() => viewport.FirstVisibleLine == 150);

            viewport.LastVisibleLine.Should().BeCloseTo(150 + shown, 1, "as many lines are in view as before");
            viewport.GetLines(LineCount).Should().Be(
                new LineRange(150 - Viewport.Margin, viewport.LastVisibleLine + Viewport.Margin)
            );
        });

    [Fact]
    public Task AfterScrollingToTheEndTheViewEndsAtTheLastLine() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), async (editor, viewport) => {
            editor.ShowPosition(editor.LastPosition);
            await Gui.WaitUntil(() => viewport.LastVisibleLine == LineCount - 1);

            viewport.FirstVisibleLine.Should().BeGreaterThan(LineCount / 2);
            viewport.GetLines(LineCount)
                .Should().Be(new LineRange(viewport.FirstVisibleLine - Viewport.Margin, LineCount - 1));
        });

    [Fact]
    public Task AShortTextEndsAboveTheBottom() => WithViewport("one\ntwo\nthree", (_, viewport) => {
        viewport.FirstVisibleLine.Should().Be(0);
        viewport.LastVisibleLine.Should().Be(2);
        viewport.GetLines(3).Should().Be(new LineRange(0, 2));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnEmptyTextHasOneLine() => WithViewport("", (_, viewport) => {
        viewport.LastVisibleLine.Should().Be(0);
        viewport.GetLines(1).Should().Be(new LineRange(0, 0));
        return Task.CompletedTask;
    });

    [Fact]
    public Task GetLinesStaysInsideTheDocument() =>
        WithViewport(SampleSources.Build(SampleLanguage.CSharp, LineCount), (_, viewport) => {
            // As when the control holds more lines than the tokenizer knows of, briefly.
            viewport.GetLines(5).Should().Be(new LineRange(0, 4));

            var noLines = () => viewport.GetLines(0);
            noLines.Should().Throw<ArgumentOutOfRangeException>();
            return Task.CompletedTask;
        });

    [Fact]
    public void RejectsAMissingControl() {
        var act = () => new Viewport(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
