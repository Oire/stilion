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

    /// <summary><c>VK_TAB</c> (<c>WinUser.h</c>).</summary>
    public const int Tab = 0x09;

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

    /// <summary>The virtual key of the letter F, its capital's code (<c>WinUser.h</c>).</summary>
    public const int F = 'F';

    /// <summary>The virtual key of the letter H, its capital's code (<c>WinUser.h</c>).</summary>
    public const int H = 'H';

    /// <summary><c>VK_F3</c> (<c>WinUser.h</c>).</summary>
    public const int F3 = 0x72;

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

    /// <summary><c>VK_F10</c> (<c>WinUser.h</c>).</summary>
    private const int F10 = 0x79;

    /// <summary><c>WM_SYSKEYDOWN</c> (<c>WinUser.h</c>): F10, or a key with Alt, pressed.</summary>
    private const int SystemKeyDown = 0x0104;

    /// <summary>
    /// <c>WM_CONTEXTMENU</c> (<c>WinUser.h</c>): the window's context menu is asked for, with the
    /// window in <c>wParam</c> and, from the keyboard, -1 in <c>lParam</c>.
    /// </summary>
    private const int ContextMenu = 0x007B;

    /// <summary>
    /// Asks <paramref name="window"/> for its context menu as the Applications key does: Windows sends
    /// <c>WM_CONTEXTMENU</c>, with -1 for where, as the key is released. The key itself, sent to the
    /// window, opens nothing: Windows makes the message only of a key that came through its input.
    /// </summary>
    public static void OpenContextMenuFromTheKeyboard(nint window) =>
        TomNativeMethods.SendMessage(window, ContextMenu, window, -1);

    /// <summary>
    /// Presses F10 with Shift held, in <paramref name="window"/>: F10 comes as a system key,
    /// <c>WM_SYSKEYDOWN</c>, and makes no character. Its key up isn't sent: Windows opens the
    /// context menu on the key down, and the menu's loop takes the key up, which reaching the window
    /// would open its menu bar.
    /// </summary>
    public static void PressF10WithShift(nint window) {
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
            TomNativeMethods.SendMessage(window, SystemKeyDown, F10, Press);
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

    /// <summary>
    /// Presses <paramref name="key"/> with Ctrl and Shift held, in <paramref name="window"/>, through the
    /// GUI thread's message loop, as a real key press comes: its key down and key up are posted, not
    /// sent, so the loop gives them to the frame's accelerators first, then waits until
    /// <paramref name="condition"/> holds, with the keyboard state saying Ctrl and Shift are down
    /// until then. Ctrl with a letter makes no character.
    /// </summary>
    public static async Task PostWithControlAndShift(nint window, int key, Func<bool> condition) {
        ArgumentNullException.ThrowIfNull(condition);

        var saved = new byte[256];
        if (!NativeMethods.GetKeyboardState(saved)) {
            throw new InvalidOperationException("GetKeyboardState failed.");
        }

        var pressed = (byte[])saved.Clone();
        pressed[Control] |= Down;
        pressed[LeftControl] |= Down;
        pressed[Shift] |= Down;
        pressed[LeftShift] |= Down;
        if (!NativeMethods.SetKeyboardState(pressed)) {
            throw new InvalidOperationException("SetKeyboardState failed.");
        }

        try {
            NativeMethods.PostMessage(window, KeyDown, key, Press);
            NativeMethods.PostMessage(window, KeyUp, key, Release);
            await Gui.WaitUntil(condition);
        } finally {
            NativeMethods.SetKeyboardState(saved);
        }
    }

    /// <summary>
    /// Presses <paramref name="key"/> with Ctrl held, in <paramref name="window"/>, through the GUI
    /// thread's message loop, as <see cref="PostWithControlAndShift"/> does with Shift too, then waits
    /// until <paramref name="condition"/> holds.
    /// </summary>
    public static async Task PostWithControl(nint window, int key, Func<bool> condition) {
        ArgumentNullException.ThrowIfNull(condition);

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
            NativeMethods.PostMessage(window, KeyDown, key, Press);
            NativeMethods.PostMessage(window, KeyUp, key, Release);
            await Gui.WaitUntil(condition);
        } finally {
            NativeMethods.SetKeyboardState(saved);
        }
    }

    /// <summary>
    /// Presses <paramref name="key"/> in <paramref name="window"/> through the GUI thread's message
    /// loop, as <see cref="PostWithControl"/> does with no key held, so wxWidgets' keyboard hook makes
    /// its <c>CharHook</c> and its dialog navigation sees it, then waits until
    /// <paramref name="condition"/> holds. No character is posted.
    /// </summary>
    public static Task Post(nint window, int key, Func<bool> condition) => PostHolding(window, key, [], condition);

    /// <summary>
    /// Presses <paramref name="key"/> with Shift held in <paramref name="window"/> through the GUI
    /// thread's message loop, as <see cref="Post"/> does, then waits until <paramref name="condition"/> holds.
    /// </summary>
    public static Task PostWithShift(nint window, int key, Func<bool> condition) =>
        PostHolding(window, key, [Shift, LeftShift], condition);

    /// <summary>
    /// Posts <paramref name="key"/>'s key down and key up to <paramref name="window"/> with the keyboard
    /// state saying <paramref name="held"/> are down until <paramref name="condition"/> holds.
    /// </summary>
    private static async Task PostHolding(nint window, int key, int[] held, Func<bool> condition) {
        ArgumentNullException.ThrowIfNull(condition);

        var saved = new byte[256];
        if (!NativeMethods.GetKeyboardState(saved)) {
            throw new InvalidOperationException("GetKeyboardState failed.");
        }

        var pressed = (byte[])saved.Clone();
        foreach (var heldKey in held) {
            pressed[heldKey] |= Down;
        }

        if (!NativeMethods.SetKeyboardState(pressed)) {
            throw new InvalidOperationException("SetKeyboardState failed.");
        }

        try {
            NativeMethods.PostMessage(window, KeyDown, key, Press);
            NativeMethods.PostMessage(window, KeyUp, key, Release);
            await Gui.WaitUntil(condition);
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
