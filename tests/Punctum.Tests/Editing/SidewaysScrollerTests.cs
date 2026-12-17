using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Editing;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using Xunit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;
using UiNativeMethods = Oire.Punctum.Tests.Ui.NativeMethods;

namespace Oire.Punctum.Tests.Editing;

/// <summary>
/// An editor page's <see cref="SidewaysScroller"/>, in a frame shown at a fixed size, with a
/// 300-character line, as the spike measured (<c>docs/spikes/coloring.md</c>, "Moving the caret
/// with a screen reader"): the caret moved along it scrolls the view by thirds, not a character at
/// a time, and stays in view, with the text and the selection as RichEdit leaves them.
/// </summary>
/// <remarks>
/// Keys are sent to the editor's window as the keyboard sends them, <c>WM_KEYDOWN</c> and
/// <c>WM_KEYUP</c>, or <c>WM_CHAR</c> for a character typed, with the GUI thread's keyboard state
/// saying Shift is down when it is. RichEdit scrolls to the caret only while it has the focus, so
/// the tests of RichEdit's own scrolling, which the scroller's are measured against, wait for it or
/// skip; the scroller scrolls either way.
/// </remarks>
public sealed class SidewaysScrollerTests {
    private const int LineLength = 300;

    /// <summary>A key down's flags: a repeat count of 1.</summary>
    private const nint Press = 1;

    /// <summary><c>WM_KEYUP</c> (<c>WinUser.h</c>).</summary>
    private const int KeyUp = 0x0101;

    /// <summary><c>VK_LSHIFT</c> (<c>WinUser.h</c>): the left Shift, which a real press sets too.</summary>
    private const int LeftShift = 0xA0;

    /// <summary>The bit of a key's state that says it is down.</summary>
    private const byte Down = 0x80;

    /// <summary><c>OBJID_HSCROLL</c> (<c>WinUser.h</c>, <c>0xFFFFFFFA</c>): the horizontal scroll bar.</summary>
    private const int HorizontalScrollBar = -6;

    /// <summary>A key up's flags: a repeat count of 1, the previous state and the transition set.</summary>
    private static readonly nint Release = unchecked((nint)0xC0000001);

    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// How long to wait for the system to make the test's window active before skipping: well under
    /// <see cref="Gui.Timeout"/>.
    /// </summary>
    private static readonly TimeSpan ActivationTimeout = TimeSpan.FromSeconds(3);

    /// <summary>How long to give the WinEvents of the keys pressed to arrive.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>A 300-character line, far wider than the frame, then a short one.</summary>
    private static readonly string Text =
        String.Concat(Enumerable.Range(0, LineLength / 10).Select(index => $"word{index:D4}, ")) + "\nshort line\n";

    /// <summary>
    /// Shows an editor page filling a frame, holding <see cref="Text"/> as a plain text file just
    /// opened, with the insertion point at its start, runs <paramref name="body"/>, and destroys
    /// the frame.
    /// </summary>
    private static Task WithPage(Func<Frame, EditorPage, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(SidewaysScrollerTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            // A face every Windows has, at a size that makes the line about two and a half views
            // wide, whatever the default face installed.
            EditorPage page = new(frame, Catalog, LightPlus) { TextFont = new EditorFont("Consolas", 8) };
            frame.Show();
            page.ShowText(Text, ".txt");
            await body(frame, page);
        } finally {
            frame.Destroy();
        }
    });

    private static Task WithPage(Action<EditorPage> body) => WithPage((_, page) => {
        body(page);
        return Task.CompletedTask;
    });

    /// <summary>How far the editor is scrolled sideways, in pixels (<c>EM_GETSCROLLPOS</c>).</summary>
    private static int ScrolledX(TextCtrl editor) {
        TomNativeMethods.SendMessageForPoint(editor.NativeHandle, RichEdit.EmGetScrollPos, 0, out var point);
        return point.X;
    }

    /// <summary>
    /// Presses <paramref name="key"/> <paramref name="count"/> times, with Shift held when
    /// <paramref name="withShift"/>, and counts how often the editor scrolled sideways. After each
    /// press, the caret, at the selection's active end <paramref name="activeEnd"/> gives, is in view.
    /// </summary>
    private static int PressAndCountScrolls(
        TextCtrl editor,
        int key,
        int count,
        bool withShift = false,
        Func<int>? activeEnd = null
    ) {
        var scrolls = 0;
        var scrolled = ScrolledX(editor);
        for (var press = 0; press < count; press++) {
            if (withShift) {
                WithShiftDown(() => PressKey(editor, key));
            } else {
                PressKey(editor, key);
            }

            var now = ScrolledX(editor);
            if (now != scrolled) {
                scrolls++;
                scrolled = now;
            }

            ShouldBeInView(editor, activeEnd?.Invoke() ?? editor.InsertionPoint);
        }

        return scrolls;
    }

    /// <summary>
    /// Types <paramref name="character"/> <paramref name="count"/> times, counting how often the
    /// editor scrolled sideways.
    /// </summary>
    private static int TypeAndCountScrolls(TextCtrl editor, char character, int count) {
        var scrolls = 0;
        var scrolled = ScrolledX(editor);
        for (var press = 0; press < count; press++) {
            TomNativeMethods.SendMessage(editor.NativeHandle, WindowMessage.WmChar, character, Press);
            var now = ScrolledX(editor);
            if (now != scrolled) {
                scrolls++;
                scrolled = now;
            }

            ShouldBeInView(editor, editor.InsertionPoint);
        }

        return scrolls;
    }

    private static void PressKey(TextCtrl editor, int key) {
        TomNativeMethods.SendMessage(editor.NativeHandle, WindowMessage.WmKeyDown, key, Press);
        TomNativeMethods.SendMessage(editor.NativeHandle, KeyUp, key, Release);
    }

    /// <summary>Runs <paramref name="action"/> while the GUI thread's keyboard state says Shift is down.</summary>
    private static void WithShiftDown(Action action) {
        var saved = new byte[256];
        UiNativeMethods.GetKeyboardState(saved).Should().BeTrue();
        var pressed = (byte[])saved.Clone();
        pressed[VirtualKey.Shift] |= Down;
        pressed[LeftShift] |= Down;
        UiNativeMethods.SetKeyboardState(pressed).Should().BeTrue();
        try {
            action();
        } finally {
            UiNativeMethods.SetKeyboardState(saved);
        }
    }

    /// <summary>
    /// Character <paramref name="character"/> is drawn inside the editor's formatting rectangle,
    /// left to right.
    /// </summary>
    private static void ShouldBeInView(TextCtrl editor, int character) {
        TomNativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmGetRect, 0, out RectL bounds);
        TomNativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmPosFromChar, out PointL point, character);
        point.X.Should().BeInRange(bounds.Left, bounds.Right - 1, $"the caret at {character} is in view");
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

        page.Editor.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == page.Editor);
    }

    [Fact]
    public Task ScrollsAboutFourTimesAlongTheLine() => WithPage(page => {
        var scrolls = PressAndCountScrolls(page.Editor, VirtualKey.Right, LineLength);

        // About 143 characters show in 800 pixels; each scroll brings a third more.
        scrolls.Should().BeInRange(3, 6, "the view scrolls by thirds of its width");
        page.Editor.InsertionPoint.Should().Be(LineLength, "the caret moved as RichEdit moves it");
        page.Editor.SelectionLength.Should().Be(0);
        page.Editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task ScrollsBackByThirdsToTheStartOfTheLine() => WithPage(page => {
        page.Editor.InsertionPoint = LineLength;
        page.Editor.ShowPosition(LineLength);
        ScrolledX(page.Editor).Should().BeGreaterThan(0);

        var scrolls = PressAndCountScrolls(page.Editor, VirtualKey.Left, LineLength);

        scrolls.Should().BeInRange(3, 7);
        ScrolledX(page.Editor).Should().Be(0, "the view never scrolls before the start of the lines");
        page.Editor.InsertionPoint.Should().Be(0);
    });

    // The control for the tests above: RichEdit alone scrolls once per character past the edge.
    [Fact]
    public Task RichEditAloneScrollsOncePerCharacterPastTheEdge() => WithPage(async (frame, page) => {
        await WaitForFocusOrSkip(frame, page);
        page.SidewaysScroller.IsOn = false;

        var scrolls = PressAndCountScrolls(page.Editor, VirtualKey.Right, LineLength);

        scrolls.Should().BeGreaterThan(100);
    });

    [Fact]
    public Task ScrollsByThirdsWhileTypingAtTheEndOfALongLine() => WithPage(page => {
        page.Editor.InsertionPoint = LineLength;
        page.Editor.ShowPosition(LineLength);

        var scrolls = TypeAndCountScrolls(page.Editor, 'x', 150);

        scrolls.Should().BeInRange(2, 5, "150 characters are about three thirds of the width");
        page.Editor.Value.Should().Be(Text.Insert(LineLength, new string('x', 150)));
        page.Editor.InsertionPoint.Should().Be(LineLength + 150);
    });

    [Fact]
    public Task ScrollsByThirdsWhileBackspacingAlongALongLine() => WithPage(page => {
        page.Editor.InsertionPoint = LineLength;
        page.Editor.ShowPosition(LineLength);

        var scrolls = PressAndCountScrolls(page.Editor, VirtualKey.Back, LineLength);

        scrolls.Should().BeInRange(3, 7);
        page.Editor.Value.Should().Be("\nshort line\n");
    });

    [Fact]
    public Task TypingInAReadOnlyEditorScrollsNothing() => WithPage(page => {
        // At the end of the long line, in view at the right edge, where a character typed would go past it.
        page.Editor.InsertionPoint = LineLength;
        page.Editor.ShowPosition(LineLength);
        var scrolled = ScrolledX(page.Editor);
        page.Editor.IsEditable = false;

        TypeAndCountScrolls(page.Editor, 'x', 20).Should().Be(0);

        ScrolledX(page.Editor).Should().Be(scrolled);
        page.Editor.Value.Should().Be(Text);
    });

    // The active end of a selection is the caret's, which only a focused control has.
    [Fact]
    public Task ScrollsByThirdsWhileSelectingForwardAndBackward() => WithPage(async (frame, page) => {
        await WaitForFocusOrSkip(frame, page);
        page.Editor.InsertionPoint = 0;

        var forward = PressAndCountScrolls(
            page.Editor,
            VirtualKey.Right,
            LineLength,
            withShift: true,
            activeEnd: () => page.Editor.SelectionStart + page.Editor.SelectionLength
        );

        forward.Should().BeInRange(3, 6);
        page.Editor.SelectionStart.Should().Be(0);
        page.Editor.SelectionLength.Should().Be(LineLength);

        page.Editor.InsertionPoint = LineLength;
        var backward = PressAndCountScrolls(
            page.Editor,
            VirtualKey.Left,
            LineLength,
            withShift: true,
            activeEnd: () => page.Editor.SelectionStart
        );

        backward.Should().BeInRange(3, 7);
        page.Editor.SelectionStart.Should().Be(0);
        page.Editor.SelectionLength.Should().Be(LineLength);
    });

    // Its scrolling is heard as RichEdit's own is: the caret moving and the scroll bar's value
    // changing, nothing a screen reader takes for the text or its selection that RichEdit doesn't
    // raise itself.
    [Fact]
    public Task RaisesNothingRichEditsOwnScrollingDoesNot() => WithPage(async (frame, page) => {
        await WaitForFocusOrSkip(frame, page);

        async Task<HashSet<(uint EventType, int ObjectId)>> RecordArrowingAlongTheLine() {
            page.Editor.InsertionPoint = 0;
            page.Editor.ShowPosition(0);
            using WinEventRecorder recorder = new(page.Editor.NativeHandle);
            await Task.Delay(QuietPeriod);
            recorder.Clear();

            PressAndCountScrolls(page.Editor, VirtualKey.Right, LineLength);
            await Task.Delay(QuietPeriod);
            return [.. recorder.Announced.Select(recorded => (recorded.EventType, recorded.ObjectId))];
        }

        var withScroller = await RecordArrowingAlongTheLine();
        page.SidewaysScroller.IsOn = false;
        var richEditAlone = await RecordArrowingAlongTheLine();

        richEditAlone.Should().Contain(
            (WinEvent.ObjectValueChange, HorizontalScrollBar),
            "the recorder hears the scroll bar move"
        );
        withScroller.Should().BeSubsetOf(richEditAlone);
    });

    [Fact]
    public Task TurnsOffWhileLinesWrap() => WithPage(page => {
        var scroller = page.SidewaysScroller;
        scroller.IsOn.Should().BeTrue("a page starts unwrapped");

        page.IsWordWrapped = true;

        scroller.IsOn.Should().BeFalse();
        SidewaysScroller.IsSubclassed(page.Editor.NativeHandle).Should().BeFalse();

        page.IsWordWrapped = false;

        scroller.IsOn.Should().BeTrue();
        SidewaysScroller.IsSubclassed(page.Editor.NativeHandle).Should().BeTrue();
        PressAndCountScrolls(page.Editor, VirtualKey.Right, LineLength).Should().BeInRange(3, 6);
    });

    [Fact]
    public Task DisposeLeavesScrollingToRichEdit() => WithPage(page => {
        var scroller = page.SidewaysScroller;

        scroller.Dispose();
        scroller.Dispose();
        scroller.IsOn = true;

        scroller.IsOn.Should().BeFalse("a disposed scroller stays off");
        SidewaysScroller.IsSubclassed(page.Editor.NativeHandle).Should().BeFalse();
        UiaProviderBlocker.IsSubclassed(page.Editor.NativeHandle).Should().BeTrue("the other subclasses stay");
        page.Namer.IsAttached.Should().BeTrue();
    });

    // Destroying the control with the subclass in place is fine, and setting or disposing
    // afterwards does nothing. That the subclass removes itself on WM_NCDESTROY, as comctl32 asks,
    // isn't tested: once the window is gone there's no handle left to ask about it.
    [Fact]
    public Task TheControlCanBeDestroyedWithTheScrollerOn() => Gui.Run(async () => {
        Frame frame = new(null, "Scrolled");
        TextCtrl control = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.DontWrap);
        var scroller = SidewaysScroller.Attach(control);
        scroller.IsOn.Should().BeTrue();

        frame.Destroy();
        await Gui.WaitUntil(() => control.IsDisposed);

        scroller.IsOn.Should().BeFalse();
        scroller.IsOn = true;
        scroller.IsOn.Should().BeFalse();
        scroller.Dispose();
    });

    [Fact]
    public void AttachRejectsNull() {
        var attach = () => SidewaysScroller.Attach(null!);

        attach.Should().Throw<ArgumentNullException>();
    }
}
