using Oire.Stilion.Utils.Constants;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Presses keys in a window as the keyboard does, with no input sent to the system: the window
/// gets <c>WM_KEYDOWN</c>, the <c>WM_CHAR</c> that <c>TranslateMessage</c> would make of it, and
/// <c>WM_KEYUP</c>, while the GUI thread's keyboard state says Shift or Ctrl is down, and every
/// other key up, as <c>GetKeyState</c> reads it for wxWidgets, RichEdit and Stilion. So it needs no
/// focus and no foreground window, which a test run can't count on, and doesn't depend on the keys
/// the user holds or held while the run goes on.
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

    /// <summary><c>VK_LEFT</c> (<c>WinUser.h</c>): the left arrow.</summary>
    public const int Left = 0x25;

    /// <summary><c>VK_LBUTTON</c> (<c>WinUser.h</c>): the left mouse button, as the thread's state holds it.</summary>
    private const int LeftButton = 0x01;

    /// <summary><c>VK_UP</c> (<c>WinUser.h</c>): the up arrow.</summary>
    public const int UpArrow = 0x26;

    /// <summary><c>VK_DOWN</c> (<c>WinUser.h</c>): the down arrow.</summary>
    public const int DownArrow = 0x28;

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

    /// <summary><c>VK_F2</c> (<c>WinUser.h</c>).</summary>
    public const int F2 = 0x71;

    /// <summary><c>VK_F6</c> (<c>WinUser.h</c>).</summary>
    public const int F6 = 0x75;

    /// <summary><c>VK_SHIFT</c> (<c>WinUser.h</c>).</summary>
    private const int Shift = 0x10;

    /// <summary><c>VK_CONTROL</c> (<c>WinUser.h</c>).</summary>
    private const int Control = 0x11;

    /// <summary><c>VK_LCONTROL</c> (<c>WinUser.h</c>): the left Ctrl, which a real press sets too.</summary>
    private const int LeftControl = 0xA2;

    /// <summary><c>VK_LSHIFT</c> (<c>WinUser.h</c>): the left Shift, which a real press sets too.</summary>
    private const int LeftShift = 0xA0;

    /// <summary><c>VK_MENU</c> (<c>WinUser.h</c>): Alt.</summary>
    private const int Alt = 0x12;

    /// <summary><c>VK_LMENU</c> (<c>WinUser.h</c>): the left Alt, which a real press sets too.</summary>
    private const int LeftAlt = 0xA4;

    /// <summary><c>WM_KEYDOWN</c> (<c>WinUser.h</c>).</summary>
    public const int KeyDown = 0x0100;

    /// <summary><c>WM_KEYUP</c> (<c>WinUser.h</c>).</summary>
    public const int KeyUp = 0x0101;

    /// <summary>A key down's flags: a repeat count of 1.</summary>
    private const nint Press = 1;

    /// <summary>
    /// The flag of a key that isn't on the numeric keypad though it has a twin there, such as Insert
    /// (<c>KF_EXTENDED</c>, <c>WinUser.h</c>).
    /// </summary>
    private const nint Extended = 0x01000000;

    /// <summary>A key up's flags: a repeat count of 1, the previous state and the transition set.</summary>
    private static readonly nint Release = unchecked((nint)0xC0000001);

    /// <summary>The bit of a key's state that says it is down.</summary>
    private const byte Down = 0x80;

    /// <summary>The bit of a key's state that says it is toggled, as Caps Lock is when it's on.</summary>
    private const byte Toggled = 0x01;

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, in <paramref name="window"/>: its key down,
    /// the character it makes, if it makes one, and its key up, with every key up.
    /// </summary>
    public static void PressKey(nint window, int key, char? character = null) => WithHeld([], () => {
        InteropMethods.SendMessage(window, KeyDown, key, Press);
        if (character is { } typed) {
            InteropMethods.SendMessage(window, WindowMessage.WmChar, typed, Press);
        }

        InteropMethods.SendMessage(window, KeyUp, key, Release);
    });

    /// <summary>
    /// Types <paramref name="character"/> in <paramref name="window"/>: the <c>WM_CHAR</c> alone,
    /// with every key up.
    /// </summary>
    public static void Type(nint window, char character) =>
        WithHeld([], () => InteropMethods.SendMessage(window, WindowMessage.WmChar, character, Press));

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, with Shift held, in <paramref name="window"/>:
    /// the character it makes is <paramref name="character"/>.
    /// </summary>
    public static void PressWithShift(nint window, int key, char character) => WithHeld(ShiftKeys, () => {
        InteropMethods.SendMessage(window, KeyDown, key, Press);
        InteropMethods.SendMessage(window, WindowMessage.WmChar, character, Press);
        InteropMethods.SendMessage(window, KeyUp, key, Release);
    });

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, with Shift held, in <paramref name="window"/>:
    /// its key down and key up, no character, as an arrow key makes none. <paramref name="isExtended"/> tells
    /// Insert or Delete from the numeric keypad's.
    /// </summary>
    public static void PressKeyWithShift(nint window, int key, bool isExtended = false) => WithHeld(ShiftKeys, () => {
        InteropMethods.SendMessage(window, KeyDown, key, Press | (isExtended ? Extended : 0));
        InteropMethods.SendMessage(window, KeyUp, key, Release | (isExtended ? Extended : 0));
    });

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, in <paramref name="window"/> with the left mouse
    /// button down in the thread's state, as it is while a control changes on a click: its key down
    /// and key up, no character. No real button is pressed.
    /// </summary>
    public static void PressKeyWithLeftButtonDown(nint window, int key) => WithHeld([LeftButton], () => {
        InteropMethods.SendMessage(window, KeyDown, key, Press);
        InteropMethods.SendMessage(window, KeyUp, key, Release);
    });

    /// <summary>
    /// Presses <paramref name="key"/>, a virtual key, with Ctrl held, in <paramref name="window"/>:
    /// its key down and key up, no character, as Ctrl with a letter makes none. <paramref name="isExtended"/>
    /// tells Insert or Delete from the numeric keypad's.
    /// </summary>
    public static void PressKeyWithControl(nint window, int key, bool isExtended = false) => WithHeld(ControlKeys, () => {
        InteropMethods.SendMessage(window, KeyDown, key, Press | (isExtended ? Extended : 0));
        InteropMethods.SendMessage(window, KeyUp, key, Release | (isExtended ? Extended : 0));
    });

    /// <summary><c>VK_F10</c> (<c>WinUser.h</c>).</summary>
    public const int F10 = 0x79;

    /// <summary><c>WM_SYSKEYDOWN</c> (<c>WinUser.h</c>): F10, or a key with Alt, pressed.</summary>
    private const int SystemKeyDown = 0x0104;

    /// <summary><c>WM_SYSKEYUP</c> (<c>WinUser.h</c>): F10, or a key with Alt, released.</summary>
    private const int SystemKeyUp = 0x0105;

    /// <summary>A system key's context code (<c>KF_ALTDOWN</c>, <c>WinUser.h</c>, in the high word): Alt is down.</summary>
    private const nint AltContext = 0x20000000;

    /// <summary><c>VK_F4</c> (<c>WinUser.h</c>).</summary>
    public const int F4 = 0x73;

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
        WithHeld([], () => InteropMethods.SendMessage(window, ContextMenu, window, -1));

    /// <summary>
    /// Presses F10 with Shift held, in <paramref name="window"/>: F10 comes as a system key,
    /// <c>WM_SYSKEYDOWN</c>, and makes no character. Its key up isn't sent: Windows opens the
    /// context menu on the key down, and the menu's loop takes the key up, which reaching the window
    /// would open its menu bar.
    /// </summary>
    public static void PressF10WithShift(nint window) =>
        WithHeld(ShiftKeys, () => InteropMethods.SendMessage(window, SystemKeyDown, F10, Press));

    /// <summary>
    /// Runs <paramref name="action"/> while the GUI thread's keyboard state says Ctrl is down, and
    /// every other key up, as it does while the user holds Ctrl alone and a shortcut such as
    /// Ctrl+Tab runs its command.
    /// </summary>
    public static void WithControlDown(Action action) {
        ArgumentNullException.ThrowIfNull(action);

        WithHeld(ControlKeys, action);
    }

    /// <summary>
    /// Presses <paramref name="key"/> with Ctrl and Shift held, in <paramref name="window"/>, through the
    /// GUI thread's message loop, as a real key press comes: its key down and key up are posted, not
    /// sent, so the loop gives them to the frame's accelerators first, then waits until
    /// <paramref name="condition"/> holds, with the keyboard state saying Ctrl and Shift are down
    /// until then. Ctrl with a letter makes no character.
    /// </summary>
    public static Task PostWithControlAndShift(nint window, int key, Func<bool> condition) =>
        PostHolding(window, key, [.. ControlKeys, .. ShiftKeys], condition);

    /// <summary>
    /// Presses <paramref name="key"/> with Ctrl and Alt held, in <paramref name="window"/>, through the
    /// GUI thread's message loop, as <see cref="PostWithControlAndShift"/> does with Shift: with Ctrl
    /// down too, Alt makes a key down of <c>WM_KEYDOWN</c>, not <c>WM_SYSKEYDOWN</c>. Then waits until
    /// <paramref name="condition"/> holds.
    /// </summary>
    public static Task PostWithControlAndAlt(nint window, int key, Func<bool> condition) =>
        PostHolding(window, key, [.. ControlKeys, .. AltKeys], condition);

    /// <summary>
    /// Presses <paramref name="key"/> with Alt held, in <paramref name="window"/>, through the GUI
    /// thread's message loop, as a real key press comes: Alt alone makes a system key, so its key down
    /// and key up are <c>WM_SYSKEYDOWN</c> and <c>WM_SYSKEYUP</c> with the context code (Alt down)
    /// set, posted, so the loop gives them to the frame's accelerators first, and to
    /// <c>DefWindowProc</c>, which makes <c>WM_SYSCOMMAND</c> <c>SC_CLOSE</c> of Alt+F4, when none
    /// takes it. Then waits until <paramref name="condition"/> holds, with the keyboard state saying
    /// Alt is down until then, or until <see cref="ReleaseAll"/>.
    /// </summary>
    public static async Task PostWithAlt(nint window, int key, Func<bool> condition) {
        ArgumentNullException.ThrowIfNull(condition);

        Hold(AltKeys);
        try {
            NativeMethods.PostMessage(window, SystemKeyDown, key, Press | AltContext);
            NativeMethods.PostMessage(window, SystemKeyUp, key, Release | AltContext);
            await Gui.WaitUntil(condition);
        } finally {
            ReleaseAll();
        }
    }

    /// <summary>
    /// Presses <paramref name="key"/> with Ctrl held, in <paramref name="window"/>, through the GUI
    /// thread's message loop, as <see cref="PostWithControlAndShift"/> does with Shift too, then waits
    /// until <paramref name="condition"/> holds.
    /// </summary>
    public static Task PostWithControl(nint window, int key, Func<bool> condition) =>
        PostHolding(window, key, ControlKeys, condition);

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
        PostHolding(window, key, ShiftKeys, condition);

    /// <summary>
    /// Posts <paramref name="key"/>'s key down and key up to <paramref name="window"/> with the keyboard
    /// state saying <paramref name="held"/> are down, and every other key up, until
    /// <paramref name="condition"/> holds.
    /// </summary>
    private static async Task PostHolding(nint window, int key, int[] held, Func<bool> condition) {
        ArgumentNullException.ThrowIfNull(condition);

        Hold(held);
        try {
            NativeMethods.PostMessage(window, KeyDown, key, Press);
            NativeMethods.PostMessage(window, KeyUp, key, Release);
            await Gui.WaitUntil(condition);
        } finally {
            ReleaseAll();
        }
    }

    /// <summary>Presses Escape in <paramref name="window"/> while Ctrl is held: its key down alone, as a held Ctrl leaves no character.</summary>
    public static void PressEscapeWithControl(nint window) =>
        WithControlDown(() => InteropMethods.SendMessage(window, KeyDown, Escape, Press));

    /// <summary>Releases Ctrl in <paramref name="window"/>: its key up, with the keyboard state saying every key is up.</summary>
    public static void ReleaseControl(nint window) =>
        WithHeld([], () => InteropMethods.SendMessage(window, KeyUp, Control, Release));

    /// <summary>The keys a held Shift sets down, as a real press of the left one does.</summary>
    private static readonly int[] ShiftKeys = [Shift, LeftShift];

    /// <summary>The keys a held Ctrl sets down, as a real press of the left one does.</summary>
    private static readonly int[] ControlKeys = [Control, LeftControl];

    /// <summary>The keys a held Alt sets down, as a real press of the left one does.</summary>
    private static readonly int[] AltKeys = [Alt, LeftAlt];

    /// <summary>
    /// Runs <paramref name="action"/> with the GUI thread's keyboard state saying <paramref name="held"/>
    /// are down and every other key up, then every key up.
    /// </summary>
    /// <remarks>
    /// The state is set whole, never added to what the thread had: the thread's state is the
    /// keyboard's as of the last key it read, and a key the user held when one of the test's windows
    /// last had the foreground would stay down in it, so a key pressed here would come with Ctrl,
    /// say, and RichEdit would move a word rather than a character. Nothing between setting the
    /// state and sending the keys reads a message, so no key of the user's can come between.
    /// </remarks>
    private static void WithHeld(int[] held, Action action) {
        Hold(held);
        try {
            action();
        } finally {
            ReleaseAll();
        }
    }

    /// <summary>Sets every key up in the GUI thread's keyboard state, keeping Caps Lock's and Num Lock's toggles.</summary>
    /// <remarks>Call it on the GUI thread; <see cref="Gui.Run(Action)"/> does before each test's body.</remarks>
    public static void ReleaseAll() => Hold([]);

    /// <summary>
    /// Sets the GUI thread's keyboard state to <paramref name="held"/> down and every other key up,
    /// keeping each key's toggle as it was.
    /// </summary>
    private static void Hold(int[] held) {
        var state = new byte[256];
        if (!NativeMethods.GetKeyboardState(state)) {
            throw new InvalidOperationException("GetKeyboardState failed.");
        }

        for (var key = 0; key < state.Length; key++) {
            state[key] &= Toggled;
        }

        foreach (var heldKey in held) {
            state[heldKey] |= Down;
        }

        if (!NativeMethods.SetKeyboardState(state)) {
            throw new InvalidOperationException("SetKeyboardState failed.");
        }
    }
}
