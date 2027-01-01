namespace Oire.Stilion.Utils.Constants;

/// <summary>
/// The MSAA WinEvents a screen reader acts on for an edit control or a list, and the values that go with
/// them, from <c>WinUser.h</c>. Coloring must raise none of them; only the tests use these, to
/// prove it.
/// </summary>
internal static class WinEvent {
    /// <summary>
    /// <c>WINEVENT_OUTOFCONTEXT</c> (<c>WinUser.h</c>): <c>SetWinEventHook</c> calls back
    /// asynchronously, through the message loop of the thread that set the hook.
    /// </summary>
    public const uint OutOfContext = 0x0000;

    /// <summary>
    /// <c>WINEVENT_INCONTEXT</c> (<c>WinUser.h</c>): <c>SetWinEventHook</c> calls back at once, in the process and on the
    /// thread that raised the event, which waits for it, as it does for JAWS.
    /// </summary>
    public const uint InContext = 0x0004;

    /// <summary><c>EVENT_OBJECT_CREATE</c> (<c>WinUser.h</c>): an object was made, such as a window or a tree's item.</summary>
    public const uint ObjectCreate = 0x8000;

    /// <summary><c>EVENT_OBJECT_DESTROY</c> (<c>WinUser.h</c>): an object is gone.</summary>
    public const uint ObjectDestroy = 0x8001;

    /// <summary><c>EVENT_OBJECT_SHOW</c> (<c>WinUser.h</c>): a hidden object shows.</summary>
    public const uint ObjectShow = 0x8002;

    /// <summary><c>EVENT_OBJECT_HIDE</c> (<c>WinUser.h</c>): an object is hidden.</summary>
    public const uint ObjectHide = 0x8003;

    /// <summary><c>EVENT_OBJECT_FOCUS</c> (<c>WinUser.h</c>): an object, such as a list's item, took the focus.</summary>
    public const uint ObjectFocus = 0x8005;

    /// <summary><c>EVENT_OBJECT_SELECTION</c> (<c>WinUser.h</c>): the selected item changed.</summary>
    public const uint ObjectSelection = 0x8006;

    /// <summary>
    /// <c>EVENT_OBJECT_SELECTIONWITHIN</c> (<c>WinUser.h</c>): many of a list's items were selected, or no longer are, at
    /// once.
    /// </summary>
    public const uint ObjectSelectionWithin = 0x8009;

    /// <summary>
    /// <c>EVENT_OBJECT_LOCATIONCHANGE</c> (<c>WinUser.h</c>): an object moved; with
    /// <see cref="ObjectId.Caret"/>, the caret moved.
    /// </summary>
    public const uint ObjectLocationChange = 0x800B;

    /// <summary><c>EVENT_OBJECT_NAMECHANGE</c> (<c>WinUser.h</c>): an object's name changed.</summary>
    public const uint ObjectNameChange = 0x800C;

    /// <summary>
    /// <c>EVENT_OBJECT_VALUECHANGE</c> (<c>WinUser.h</c>): an object's value, an edit control's
    /// text, changed.
    /// </summary>
    public const uint ObjectValueChange = 0x800E;

    /// <summary><c>EVENT_OBJECT_TEXTSELECTIONCHANGED</c> (<c>WinUser.h</c>): the text selection changed.</summary>
    public const uint ObjectTextSelectionChanged = 0x8014;

    /// <summary><c>EVENT_OBJECT_CONTENTSCROLLED</c> (<c>WinUser.h</c>): a window's content scrolled.</summary>
    public const uint ObjectContentScrolled = 0x8015;
}
