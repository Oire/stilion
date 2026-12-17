using Oire.Punctum.Utils.Constants;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Presses keys in a window as the keyboard does, with no input sent to the system: the window
/// gets <c>WM_KEYDOWN</c>, the <c>WM_CHAR</c> that <c>TranslateMessage</c> would make of it, and
/// <c>WM_KEYUP</c>, while the GUI thread's keyboard state says Shift or Ctrl is down, as
/// <c>GetKeyState</c> reads it for wxWidgets, RichEdit and Punctum. So it needs no focus and no foreground
/// window, which a test run can't count on.
/// </summary>
/// <remarks>
/// wxWidgets raises <c>KeyDown</c> from <c>WM_KEYDOWN</c>, and drops the <c>WM_CHAR</c> after a
/// key a handler took without skipping it, as it does for a real key press. Call it on the GUI
/// thread, which owns the window.
/// </remarks>
internal static class KeyPresser {
    /// <summary><c>VK_RETURN</c> (<c>WinUser.h</c>): Enter.</summary>
    public const int Return = 0x0D;

    /// <summary><c>VK_ESCAPE</c> (<c>WinUser.h</c>).</summary>
    public const int Escape = 0x1B;

    /// <summary><c>VK_BACK</c> (<c>WinUser.h</c>): Backspace.</summary>
    public const int Back = 0x08;

    /// <summary><c>VK_DELETE</c> (<c>WinUser.h</c>).</summary>
    public const int Delete = 0x2E;

    /// <summary><c>VK_RIGHT</c> (<c>WinUser.h</c>): the right arrow.</summary>
    public const int Right = 0x27;

    /// <summary>The virtual key of the letter X, its capital's code (<c>WinUser.h</c>).</summary>
    public const int X = 'X';

    /// <summary>The virtual key of the letter V, its capital's code (<c>WinUser.h</c>).</summary>
    public const int V = 'V';

    /// <summary><c>VK_SHIFT</c> (<c>WinUser.h</c>).</summary>
    private const int Shift = 0x10;

    /// <summary><c>VK_CONTROL</c> (<c>WinUser.h</c>).</summary>
    private const int Control = 0x11;

    /// <summary><c>VK_LCONTROL</c> (<c>WinUser.h</c>): the left Ctrl, which a real press sets too.</summary>
    private const int LeftControl = 0xA2;

    /// <summary><c>VK_LSHIFT</c> (<c>WinUser.h</c>): the left Shift, which a real press sets too.</summary>
    private const int LeftShift = 0xA0;

    /// <summary><c>WM_KEYDOWN</c> (<c>WinUser.h</c>).</summary>
    public const int KeyDown = 0x0100;

    /// <summary><c>WM_KEYUP</c> (<c>WinUser.h</c>).</summary>
    public const int KeyUp = 0x0101;

    /// <summary>A key down's flags: a repeat count of 1.</summary>
    private const nint Press = 1;

    /// <summary>A key up's flags: a repeat count of 1, the previous state and the transition set.</summary>
    private static readonly nint Release = unchecked((nint)0xC0000001);

    /// <summary>The bit of a key's state that says it is down.</summary>
    private const byte Down = 0x80;

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, in <paramref name="window"/>: its key down,
    /// the character it makes, if it makes one, and its key up.
    /// </summary>
    public static void PressKey(nint window, int key, char? character = null) {
        TomNativeMethods.SendMessage(window, KeyDown, key, Press);
        if (character is { } typed) {
            TomNativeMethods.SendMessage(window, WindowMessage.WmChar, typed, Press);
        }

        TomNativeMethods.SendMessage(window, KeyUp, key, Release);
    }

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, with Shift held, in <paramref name="window"/>:
    /// the character it makes is <paramref name="character"/>.
    /// </summary>
    public static void PressWithShift(nint window, int key, char character) {
        var saved = new byte[256];
        if (!NativeMethods.GetKeyboardState(saved)) {
            throw new InvalidOperationException("GetKeyboardState failed.");
        }

        var pressed = (byte[])saved.Clone();
        pressed[Shift] |= Down;
        pressed[LeftShift] |= Down;
        if (!NativeMethods.SetKeyboardState(pressed)) {
            throw new InvalidOperationException("SetKeyboardState failed.");
        }

        try {
            TomNativeMethods.SendMessage(window, KeyDown, key, Press);
            TomNativeMethods.SendMessage(window, WindowMessage.WmChar, character, Press);
            TomNativeMethods.SendMessage(window, KeyUp, key, Release);
        } finally {
            NativeMethods.SetKeyboardState(saved);
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> while the GUI thread's keyboard state says Ctrl is down, as it
    /// does while the user holds it and a shortcut such as Ctrl+Tab runs its command.
    /// </summary>
    public static void WithControlDown(Action action) {
        ArgumentNullException.ThrowIfNull(action);

        var saved = new byte[256];
        if (!NativeMethods.GetKeyboardState(saved)) {
            throw new InvalidOperationException("GetKeyboardState failed.");
        }

        var pressed = (byte[])saved.Clone();
        pressed[Control] |= Down;
        pressed[LeftControl] |= Down;
        if (!NativeMethods.SetKeyboardState(pressed)) {
            throw new InvalidOperationException("SetKeyboardState failed.");
        }

        try {
            action();
        } finally {
            NativeMethods.SetKeyboardState(saved);
        }
    }

    /// <summary>Presses Escape in <paramref name="window"/> while Ctrl is held: its key down alone, as a held Ctrl leaves no character.</summary>
    public static void PressEscapeWithControl(nint window) =>
        WithControlDown(() => TomNativeMethods.SendMessage(window, KeyDown, Escape, Press));

    /// <summary>Releases Ctrl in <paramref name="window"/>: its key up, with the keyboard state saying it's up.</summary>
    public static void ReleaseControl(nint window) => TomNativeMethods.SendMessage(window, KeyUp, Control, Release);
}
