namespace Oire.Stilion.Utils.Constants;

/// <summary>What <c>GetGUIThreadInfo</c> says a thread is doing, from <c>WinUser.h</c>.</summary>
internal static class GuiThread {
    /// <summary><c>GUI_INMENUMODE</c> (<c>WinUser.h</c>): the thread waits in a menu's loop: a menu is open.</summary>
    public const uint InMenuMode = 0x4;

    /// <summary><c>GUI_POPUPMENUMODE</c> (<c>WinUser.h</c>): the menu is a popup menu, such as a context menu.</summary>
    public const uint InPopupMenuMode = 0x10;
}
