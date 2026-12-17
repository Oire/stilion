using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Editing;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// An editor page's word wrap (<see cref="EditorPage.IsWordWrapped"/>), in a frame shown at a fixed
/// size: it wraps and unwraps, keeps the first text line in view and the selection, leaves the text,
/// the undo history and the modified flag alone, and raises nothing a screen reader announces.
/// </summary>
/// <remarks>
/// Only MSAA WinEvents are listened to: the page refuses RichEdit's own UI Automation provider, and
/// the managed client in this process hears nothing from UI Automation's proxy, typing included
/// (<see cref="ColoringSilenceTests"/>).
/// </remarks>
public sealed class WordWrapTests {
    private const int LineCount = 300;

    /// <summary><c>EM_SETSEL</c> (<c>WinUser.h</c>): selects from the anchor in <c>wParam</c> to the caret in <c>lParam</c>.</summary>
    private const int EmSetSel = 0x00B1;

    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// How long to wait for the system to make the test's window active before skipping: well under
    /// <see cref="Gui.Timeout"/>.
    /// </summary>
    private static readonly TimeSpan ActivationTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long to wait for events that don't come: silence can't be waited for, only given time to
    /// break.
    /// </summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// C#, a few hundred lines, every third ending in a comment long enough to wrap in the frame.
    /// </summary>
    private static readonly string Text = WithLongComments(SampleSources.Build(SampleLanguage.CSharp, LineCount));

    /// <summary>
    /// Shows an editor page filling a frame, holding <see cref="Text"/> as a C# file just opened, with
    /// the focus in its editor, runs <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithPage(Func<Frame, EditorPage, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(WordWrapTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            frame.Show();
            page.ShowText(Text, ".cs");
            await body(frame, page);
        } finally {
            frame.Destroy();
        }
    });

    private static string WithLongComments(string text) {
        var comment = " // " + String.Join(" ", Enumerable.Range(0, 40).Select(word => $"word{word}"));
        return String.Join('\n', text.Split('\n').Select((line, index) => index % 3 == 0 ? line + comment : line));
    }

    /// <summary>How many display lines RichEdit has (<c>EM_GETLINECOUNT</c>), wrapped lines counted.</summary>
    private static int DisplayLineCount(TextCtrl editor) =>
        (int)TomNativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmGetLineCount, 0, 0);

    /// <summary>Whether the editor's window shows a horizontal scroll bar (<c>WS_HSCROLL</c>).</summary>
    private static bool HasHorizontalScrollBar(TextCtrl editor) =>
        (NativeMethods.GetWindowLongPtr(editor.NativeHandle, NativeMethods.GwlStyle) & NativeMethods.WsHScroll) != 0;

    /// <summary>Selects from <paramref name="anchor"/> to <paramref name="active"/>, where the caret goes (<c>EM_SETSEL</c>).</summary>
    private static void Select(TextCtrl editor, int anchor, int active) =>
        TomNativeMethods.SendMessage(editor.NativeHandle, EmSetSel, anchor, active);

    [Fact]
    public Task WrapsLongLinesToTheWindowAndBack() => WithPage((_, page) => {
        page.IsWordWrapped.Should().BeFalse("a page starts unwrapped; the window sets it from the settings");
        DisplayLineCount(page.Editor).Should().Be(LineCount);
        HasHorizontalScrollBar(page.Editor).Should().BeTrue("the long lines go past the window's edge");

        page.IsWordWrapped = true;

        page.IsWordWrapped.Should().BeTrue();
        DisplayLineCount(page.Editor).Should().BeGreaterThan(LineCount + 50, "every third line wraps");
        page.Lines.LineCount.Should().Be(LineCount, "a wrapped line is still one line");
        HasHorizontalScrollBar(page.Editor).Should().BeFalse("nothing scrolls sideways");

        page.IsWordWrapped = false;

        DisplayLineCount(page.Editor).Should().Be(LineCount);
        HasHorizontalScrollBar(page.Editor).Should().BeTrue();
        return Task.CompletedTask;
    });

    [Fact]
    public Task KeepsTheFirstTextLineInViewAndTheSelection() => WithPage(async (_, page) => {
        page.Viewport.ScrollToLine(100);
        await Gui.WaitUntil(() => page.Viewport.FirstVisibleLine == 100);
        var start = page.Lines.GetLineStart(103) + 3;
        page.Editor.SetSelection(start, start + 10);

        page.IsWordWrapped = true;

        page.Viewport.FirstVisibleLine.Should().Be(100);
        page.Editor.SelectionStart.Should().Be(start);
        page.Editor.SelectionLength.Should().Be(10);

        // Backward, as Shift+Left selects.
        Select(page.Editor, start + 10, start);
        page.IsWordWrapped = false;

        page.Viewport.FirstVisibleLine.Should().Be(100);
        page.Editor.SelectionStart.Should().Be(start);
        page.Editor.SelectionLength.Should().Be(10);
    });

    [Fact]
    public Task KeepsTheFirstTextLineInViewFromTheMiddleOfAWrappedLine() => WithPage(async (_, page) => {
        page.IsWordWrapped = true;
        // Line 120 has a long comment: its second display line at the top of the view.
        var secondPiece = (int)TomNativeMethods.SendMessage(
            page.Editor.NativeHandle,
            RichEdit.EmExLineFromChar,
            0,
            page.Lines.GetLineStart(120)
        ) + 1;
        var first = (int)TomNativeMethods.SendMessage(page.Editor.NativeHandle, RichEdit.EmGetFirstVisibleLine, 0, 0);
        TomNativeMethods.SendMessage(page.Editor.NativeHandle, RichEdit.EmLineScroll, 0, secondPiece - first);
        await Gui.WaitUntil(() => page.Viewport.FirstVisibleLine == 120);

        page.IsWordWrapped = false;

        page.Viewport.FirstVisibleLine.Should().Be(120);
    });

    [Fact]
    public Task KeepsTheTextTheUndoHistoryAndTheModifiedFlagAndRaisesNoEdit() => WithPage((_, page) => {
        page.Editor.SetSelection(5, 5);
        page.Editor.WriteText("x");
        page.Editor.DiscardEdits();
        var value = page.Editor.Value;
        List<EditedEventArgs> edits = [];
        page.Edited += (_, e) => edits.Add(e);

        page.IsWordWrapped = true;
        page.IsWordWrapped = false;

        page.Editor.Value.Should().Be(value);
        page.Editor.CanUndo.Should().BeTrue("the typed x can still be undone");
        page.Editor.CanRedo.Should().BeFalse();
        page.Editor.IsModified.Should().BeFalse("wrapping isn't editing");
        page.Document.IsModified.Should().BeFalse();
        edits.Should().BeEmpty();
        page.Lines.LineCount.Should().Be(LineCount);
        return Task.CompletedTask;
    });

    [Fact]
    public Task KeepsWrappingWhenOtherTextIsShown() => WithPage((_, page) => {
        page.IsWordWrapped = true;

        page.ShowText(WithLongComments(SampleSources.Build(SampleLanguage.CSharp, 30)), ".cs");

        DisplayLineCount(page.Editor).Should().BeGreaterThan(30 + 5);
        page.Lines.LineCount.Should().Be(30);
        return Task.CompletedTask;
    });

    // The caret's place on the screen changes as the lines flow again, and the scroll bars' ranges
    // with it; nothing a screen reader reads as the text, its value or its selection changes.
    [Fact]
    public Task RaisesNothingAScreenReaderAnnounces() => WithPage(async (frame, page) => {
        // Scrolled, so the view is put back on its first text line each time.
        page.Viewport.ScrollToLine(100);
        await Gui.WaitUntil(() => page.Viewport.FirstVisibleLine == 100);
        var start = page.Lines.GetLineStart(102) + 3;
        page.Editor.SetSelection(start, start);
        using WinEventRecorder recorder = new(page.Editor.NativeHandle);
        await WaitUntilIdle(frame);
        await Task.Delay(QuietPeriod);
        recorder.Clear();

        page.IsWordWrapped = true;
        page.IsWordWrapped = false;
        await WaitUntilIdle(frame);
        await Task.Delay(QuietPeriod);

        recorder.Announced.Where(recorded => !IsCaretMove(recorded) && !IsScrollBarChange(recorded))
            .Should().BeEmpty("word wrap changes neither the text nor its selection (all events: {0})",
                String.Join(", ", recorder.Events.Take(20)));
        page.Editor.SelectionStart.Should().Be(start);
        page.Viewport.FirstVisibleLine.Should().Be(100);
    });

    // The control for the test above: the recorder hears an edit.
    [Fact]
    public Task WinEventRecorderHearsAWrittenCharacter() => WithPage(async (_, page) => {
        using WinEventRecorder recorder = new(page.Editor.NativeHandle);

        page.Editor.WriteText("x");

        await Gui.WaitUntil(() =>
            recorder.Announced.Any(recorded => recorded.EventType == WinEvent.ObjectTextSelectionChanged)
        );
    });

    [Fact]
    public Task KeepsTheCaretAtTheActiveEndOfABackwardSelection() => WithPage(async (frame, page) => {
        await WaitForFocusOrSkip(frame, page);
        var start = page.Lines.GetLineStart(3) + 2;
        Select(page.Editor, start + 8, start);

        page.IsWordWrapped = true;
        await WaitUntilIdle(frame);

        NativeMethods.GetCaretPos(out var packed).Should().BeTrue();
        PointL caret = new((int)(packed & 0xFFFFFFFF), (int)(packed >> 32));
        TomNativeMethods.SendMessage(page.Editor.NativeHandle, RichEdit.EmCharFromPos, 0, in caret)
            .Should().Be(start, "the caret stays at the selection's start, where Shift+Left left it");
        page.Editor.SelectionLength.Should().Be(8);
    });

    private static bool IsCaretMove(RecordedWinEvent recorded) =>
        recorded.EventType == WinEvent.ObjectLocationChange && recorded.ObjectId == ObjectId.Caret;

    /// <summary>A scroll bar's value changing (<c>OBJID_VSCROLL</c>, -5, or <c>OBJID_HSCROLL</c>, -6).</summary>
    private static bool IsScrollBarChange(RecordedWinEvent recorded) =>
        recorded.EventType == WinEvent.ObjectValueChange && recorded.ObjectId is -5 or -6;

    /// <summary>Lets the event loop run until the frame next goes idle.</summary>
    private static async Task WaitUntilIdle(Frame frame) {
        var idle = false;
        void OnIdle(object? sender, IdleEventArgs e) {
            e.Skip();
            idle = true;
        }

        frame.Idle += OnIdle;
        try {
            await Gui.WaitUntil(() => idle);
        } finally {
            frame.Idle -= OnIdle;
        }
    }

    /// <summary>
    /// Waits until the editor has the focus, or skips the test when the system won't make the
    /// frame active, as it lets only the foreground application take the focus.
    /// </summary>
    private static async Task WaitForFocusOrSkip(Frame frame, EditorPage page) {
        try {
            await Gui.WaitUntil(() => frame.IsActive, ActivationTimeout);
        } catch (TimeoutException) {
            Assert.Skip("The system did not make the test's window active.");
        }

        await Gui.WaitUntil(() => Window.FindFocus() == page.Editor);
    }
}
