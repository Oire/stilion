using System.Runtime.ExceptionServices;
using AwesomeAssertions;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Opens a menu of a frame's menu bar as Alt with its letter does, looks at its items while it is open,
/// and closes it. A message alone, such as <c>WM_INITMENUPOPUP</c>, opens nothing: it is what Windows
/// sends for a shortcut too, whose item isn't disabled then (<see cref="Stilion.Ui.Commands.MenuBuilder"/>).
/// </summary>
internal static class MenuBarOpener {
    /// <summary><c>WM_SYSCOMMAND</c> (<c>WinUser.h</c>).</summary>
    private const int SystemCommand = 0x0112;

    /// <summary><c>SC_KEYMENU</c> (<c>WinUser.h</c>): opens the menu whose mnemonic is in <c>lParam</c>.</summary>
    private const nint KeyMenu = 0xF100;

    /// <summary><c>WM_CANCELMODE</c> (<c>WinUser.h</c>): the default window procedure ends the window's menu.</summary>
    private const int CancelMode = 0x001F;

    /// <summary>
    /// Opens the menu at <paramref name="position"/> of <paramref name="frame"/>'s menu bar, and returns
    /// once it has closed, which something else must see to, such as <see cref="PopupMenuCloser"/>.
    /// Must be called on the GUI thread, which waits in the menu's loop meanwhile. The frame must be shown
    /// and have the focus, or Windows opens nothing.
    /// </summary>
    public static void Open(Frame frame, int position) {
        ArgumentNullException.ThrowIfNull(frame);

        var bar = frame.MenuBar ?? throw new InvalidOperationException("The frame has no menu bar.");
        var title = bar.GetMenuLabel(position);
        var mnemonic = Char.ToLowerInvariant(title[title.IndexOf('&', StringComparison.Ordinal) + 1]);
        InteropMethods.SendMessage(frame.NativeHandle, SystemCommand, KeyMenu, mnemonic);
    }

    /// <summary>
    /// Opens the menu at <paramref name="position"/> of <paramref name="frame"/>'s menu bar, runs
    /// <paramref name="whileOpen"/> on it, its items as the user would find them, and returns once it has
    /// closed. Must be called on the GUI thread, which waits in the menu's loop meanwhile.
    /// </summary>
    /// <exception cref="InvalidOperationException">The menu didn't open.</exception>
    public static void WithMenuOpen(Frame frame, int position, Action<Menu> whileOpen) {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(whileOpen);

        var menu = frame.MenuBar!.Menus[position];
        var hasOpened = false;
        ExceptionDispatchInfo? failure = null;

        // Added after the frame's own handlers, so it runs once they have set the items.
        void OnMenuOpened(object? sender, MenuEventArgs e) {
            e.Skip();
            if (hasOpened) {
                return;
            }

            // Queued first: the loop takes it once the menu is open, and ends, whatever happens here.
            NativeMethods.PostMessage(frame.NativeHandle, CancelMode, 0, 0);
            hasOpened = true;
            try {
                e.Menu.Should().BeSameAs(menu);
                whileOpen(menu);
            } catch (Exception error) {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        }

        frame.MenuOpened += OnMenuOpened;
        try {
            Open(frame, position);
        } finally {
            frame.MenuOpened -= OnMenuOpened;
        }

        failure?.Throw();
        if (!hasOpened) {
            throw new InvalidOperationException($"The menu at {position} didn't open.");
        }
    }
}
