using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Oire.Stilion.Coloring.Tom;
using Oire.Stilion.Interop;
using Oire.Stilion.Utils.Constants;
using WxKit;
using KeyboardMethods = Oire.Stilion.Ui.NativeMethods;

namespace Oire.Stilion.Editing;

/// <summary>
/// Scrolls a RichEdit text control sideways by a third of its width ahead of the caret, as the
/// plain Edit control does, when a key is about to take the caret past its right or left edge:
/// left to itself, RichEdit scrolls one character and repaints the view on every key from there
/// (<c>docs/spikes/coloring.md</c>, "Moving the caret with a screen reader").
/// </summary>
/// <remarks>
/// <para>
/// The control's window is subclassed, and before the control handles a key that moves the caret
/// one character along its line (Left and Right, with Shift or without, Backspace, a character
/// typed), the scroller finds where the caret will be (<c>EM_POSFROMCHAR</c>). When that is
/// past the formatting rectangle's edge (<c>EM_GETRECT</c>), it scrolls (<c>EM_GETSCROLLPOS</c>,
/// <c>EM_SETSCROLLPOS</c>) so the caret lands a third of the width inside the edge it was heading
/// for, never before the start of the line. The control then finds the caret in view and doesn't
/// scroll. Any other key, and a caret moved any other way, is left to the control, which scrolls
/// once for it.
/// </para>
/// <para>
/// It only scrolls: the selection, the caret and the text stay as they are, and a screen reader
/// hears what the control's own scrolling raises, the scroll bar's value changing. With word wrap
/// on there's nothing to scroll sideways: turn it off (<see cref="IsOn"/>).
/// </para>
/// <para>
/// The subclass procedure is a static <see cref="UnmanagedCallersOnlyAttribute"/> method, so it
/// works under Native AOT and holds no managed object; whether the scroller is on is whether the
/// subclass is in place. It removes itself on <c>WM_NCDESTROY</c>, as comctl32 asks, so the control
/// may be destroyed without <see cref="Dispose"/>. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed unsafe class SidewaysScroller: IDisposable {
    /// <summary>The subclass's ID, which with the procedure names it to comctl32.</summary>
    private const nuint SubclassId = 1;

    /// <summary>The caret lands this fraction of the width inside the edge, as in the Edit control.</summary>
    private const int Fraction = 3;

    /// <summary><c>DEL</c>, the character Ctrl+Backspace types, which deletes a word.</summary>
    private const char Delete = '\x7F';

    private readonly TextCtrl control;
    private readonly nint handle;
    private bool isOn;
    private bool isDisposed;

    private SidewaysScroller(TextCtrl control, nint handle) {
        this.control = control;
        this.handle = handle;
        isOn = true;
    }

    /// <summary>
    /// Whether the scroller is on: the subclass is in place on the control's window. On once
    /// attached; turned off while lines wrap, and with the control's destruction. Setting it does
    /// nothing once the scroller is disposed or the control destroyed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The subclass couldn't be set again.</exception>
    public bool IsOn {
        get => isOn && !control.IsDisposed && IsSubclassed(handle);
        set {
            if (isDisposed || control.IsDisposed || value == IsOn) {
                return;
            }

            if (!value) {
                NativeMethods.RemoveWindowSubclass(handle, &SubclassProc, SubclassId);
            } else if (!NativeMethods.SetWindowSubclass(handle, &SubclassProc, SubclassId, 0)) {
                throw new InvalidOperationException("Scrolling sideways: SetWindowSubclass failed.");
            }

            isOn = value;
        }
    }

    /// <summary>Starts scrolling <paramref name="control"/>, a <c>MultiLine</c> <c>Rich2</c> text control, by thirds.</summary>
    /// <exception cref="InvalidOperationException">
    /// The control has no window, or the subclass couldn't be set.
    /// </exception>
    public static SidewaysScroller Attach(TextCtrl control) {
        ArgumentNullException.ThrowIfNull(control);

        var handle = control.NativeHandle;
        if (handle == 0) {
            throw new InvalidOperationException("Scrolling sideways: the text control has no window handle.");
        }

        if (!NativeMethods.SetWindowSubclass(handle, &SubclassProc, SubclassId, 0)) {
            throw new InvalidOperationException("Scrolling sideways: SetWindowSubclass failed.");
        }

        return new SidewaysScroller(control, handle);
    }

    /// <summary>Whether <paramref name="handle"/>'s window has the subclass in place.</summary>
    internal static bool IsSubclassed(nint handle) =>
        NativeMethods.GetWindowSubclass(handle, &SubclassProc, SubclassId, out _);

    /// <summary>Leaves sideways scrolling to the control again. Nothing happens once the control is destroyed.</summary>
    public void Dispose() {
        IsOn = false;
        isDisposed = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint SubclassProc(
        nint window,
        int message,
        nint wParam,
        nint lParam,
        nuint subclassId,
        nuint referenceData
    ) {
        if (message is WindowMessage.WmKeyDown or WindowMessage.WmChar) {
            if (FindCaretTarget(window, message, wParam) is int target) {
                ScrollAhead(window, target);
            }
        } else if (message == WindowMessage.WmNcDestroy) {
            NativeMethods.RemoveWindowSubclass(window, &SubclassProc, subclassId);
        }

        return NativeMethods.DefSubclassProc(window, message, wParam, lParam);
    }

    /// <summary>
    /// Where, in client coordinates, the caret will be once the control has handled
    /// <paramref name="message"/>, for a key that moves it one character along its line; null for
    /// any other key, and when it can't be told.
    /// </summary>
    private static int? FindCaretTarget(nint window, int message, nint wParam) {
        if (message == WindowMessage.WmKeyDown) {
            var key = (int)wParam;
            if (key is not (VirtualKey.Left or VirtualKey.Right or VirtualKey.Back)
                || IsDown(VirtualKey.Control)
                || IsDown(VirtualKey.Menu)) {
                return null;
            }

            NativeMethods.SendMessage(window, RichEdit.EmGetSel, out int start, out int end);
            if (key == VirtualKey.Back) {
                // RichEdit deletes on the key, not on the character it makes.
                if (IsReadOnly(window)) {
                    return null;
                }

                return start != end ? GetPosition(window, start).X : GetXOnSameLine(window, start, start - 1);
            }

            int? caret = start == end ? start : null;
            if (IsDown(VirtualKey.Shift) && start != end) {
                caret = FindActiveEnd(window, start, end);
            }

            // Without Shift, a selection collapses to one of its ends, which the control scrolls to.
            return caret is int from ? GetXOnSameLine(window, from, key == VirtualKey.Right ? from + 1 : from - 1) : null;
        }

        var character = (char)wParam;
        if (character is < ' ' and not '\t' or Delete || IsReadOnly(window)) {
            return null;
        }

        // Typed over the selection: the caret ends after one character more at its start, about as
        // wide as the one before it.
        NativeMethods.SendMessage(window, RichEdit.EmGetSel, out int selectionStart, out _);
        var at = GetPosition(window, selectionStart);
        var width = GetXOnSameLine(window, selectionStart, selectionStart - 1) is int before ? at.X - before : 0;
        return at.X + width;
    }

    /// <summary>
    /// The end of the selection from <paramref name="start"/> to <paramref name="end"/> that the
    /// caret is at, which Shift and an arrow move: the one nearer the caret, which a focused control
    /// has. Null when the control has no focus.
    /// </summary>
    private static int? FindActiveEnd(nint window, int start, int end) {
        if (NativeMethods.GetFocus() != window || !NativeMethods.GetCaretPos(out var caret)) {
            return null;
        }

        return Distance(caret, GetPosition(window, end)) <= Distance(caret, GetPosition(window, start)) ? end : start;
    }

    private static int Distance(PointL a, PointL b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    /// <summary>
    /// Where character <paramref name="to"/> is drawn, across: null when it isn't on the same display
    /// line as <paramref name="from"/>, or is before the text, so the caret would go to another line.
    /// </summary>
    private static int? GetXOnSameLine(nint window, int from, int to) {
        if (to < 0) {
            return null;
        }

        var origin = GetPosition(window, from);
        var target = GetPosition(window, to);
        return target.Y == origin.Y ? target.X : null;
    }

    /// <summary>Where character <paramref name="character"/> is drawn, in client coordinates (<c>EM_POSFROMCHAR</c>).</summary>
    private static PointL GetPosition(nint window, int character) {
        NativeMethods.SendMessage(window, RichEdit.EmPosFromChar, out PointL point, character);
        return point;
    }

    /// <summary>
    /// When <paramref name="target"/>, where the caret is heading, is past an edge of the formatting
    /// rectangle, scrolls so it lands a third of the width inside that edge; never before the start
    /// of the lines.
    /// </summary>
    private static void ScrollAhead(nint window, int target) {
        NativeMethods.SendMessage(window, RichEdit.EmGetRect, 0, out RectL bounds);
        var width = bounds.Right - bounds.Left;
        if (width <= 0) {
            return;
        }

        int distance;
        if (target >= bounds.Right) {
            distance = target - (bounds.Right - (width / Fraction));
        } else if (target < bounds.Left) {
            distance = target - (bounds.Left + (width / Fraction));
        } else {
            return;
        }

        NativeMethods.SendMessageForPoint(window, RichEdit.EmGetScrollPos, 0, out var scrolled);
        var x = Math.Max(0, scrolled.X + distance);
        if (x != scrolled.X) {
            NativeMethods.SendMessage(window, RichEdit.EmSetScrollPos, 0, new PointL(x, scrolled.Y));
        }
    }

    private static bool IsDown(int key) => KeyboardMethods.GetKeyState(key) < 0;

    private static bool IsReadOnly(nint window) =>
        (NativeMethods.GetWindowLongPtr(window, NativeWindowStyle.GwlStyle) & EditStyle.EsReadOnly) != 0;
}
