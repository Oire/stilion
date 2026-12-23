namespace Oire.Stilion.Utils.Constants;

/// <summary>The virtual-key codes Stilion reads the state of, or watches for.</summary>
internal static class VirtualKey {
    /// <summary><c>VK_LBUTTON</c> (<c>WinUser.h</c>): the left mouse button.</summary>
    public const int LeftButton = 0x01;

    /// <summary><c>VK_BACK</c> (<c>WinUser.h</c>): Backspace.</summary>
    public const int Back = 0x08;

    /// <summary><c>VK_SHIFT</c> (<c>WinUser.h</c>): either Shift key.</summary>
    public const int Shift = 0x10;

    /// <summary><c>VK_CONTROL</c> (<c>WinUser.h</c>): either Ctrl key.</summary>
    public const int Control = 0x11;

    /// <summary><c>VK_MENU</c> (<c>WinUser.h</c>): either Alt key.</summary>
    public const int Menu = 0x12;

    /// <summary><c>VK_LEFT</c> (<c>WinUser.h</c>): the Left Arrow key.</summary>
    public const int Left = 0x25;

    /// <summary><c>VK_RIGHT</c> (<c>WinUser.h</c>): the Right Arrow key.</summary>
    public const int Right = 0x27;
}
