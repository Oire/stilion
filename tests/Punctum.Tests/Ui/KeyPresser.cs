using Oire.Punctum.Utils.Constants;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Presses a key in a window as the keyboard does, with no input sent to the system: the window
/// gets <c>WM_KEYDOWN</c>, the <c>WM_CHAR</c> that <c>TranslateMessage</c> would make of it, and
/// <c>WM_KEYUP</c>, while the GUI thread's keyboard state says Shift is down, as
/// <c>GetKeyState</c> reads it for wxWidgets and RichEdit. So it needs no focus and no foreground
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

    /// <summary><c>VK_SHIFT</c> (<c>WinUser.h</c>).</summary>
    private const int Shift = 0x10;

    /// <summary><c>VK_LSHIFT</c> (<c>WinUser.h</c>): the left Shift, which a real press sets too.</summary>
    private const int LeftShift = 0xA0;

    /// <summary><c>WM_KEYDOWN</c> (<c>WinUser.h</c>).</summary>
    private const int KeyDown = 0x0100;

    /// <summary><c>WM_KEYUP</c> (<c>WinUser.h</c>).</summary>
    private const int KeyUp = 0x0101;

    /// <summary>The bit of a key's state that says it is down.</summary>
    private const byte Down = 0x80;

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
            // A repeat count of 1; the key up also has the previous state and the transition set.
            const nint Press = 1;
            var release = unchecked((nint)0xC0000001);
            TomNativeMethods.SendMessage(window, KeyDown, key, Press);
            TomNativeMethods.SendMessage(window, WindowMessage.WmChar, character, Press);
            TomNativeMethods.SendMessage(window, KeyUp, key, release);
        } finally {
            NativeMethods.SetKeyboardState(saved);
        }
    }
}
