using Serilog;
using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// Stilion's icon for a window's title bar, the taskbar and Alt+Tab: Windows shows its own there for a window that is
/// given none, whatever the program's icon is.
/// </summary>
internal static class WindowIcon {
    /// <summary>
    /// The program's icon among its resources. The compiler gives a project's <c>ApplicationIcon</c> the number
    /// 32512, <c>IDI_APPLICATION</c> (<c>WinUser.h</c>), which Windows reads as a number after the sign.
    /// </summary>
    private const string ResourceName = "#32512";

    /// <summary>
    /// The sizes a window can ask for: Windows' small and large icons, 16 and 32 pixels, up to twice their size.
    /// wxWidgets takes those that fit the window's screen, and others when the window goes to another screen.
    /// </summary>
    internal static readonly IReadOnlyList<int> Sizes = [16, 20, 24, 32, 40, 48, 64];

    /// <summary>Gives <paramref name="window"/> the icon of the running program; a missing one is logged.</summary>
    public static void Give(TopLevelWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        List<Icon> icons = new(Sizes.Count);
        try {
            foreach (var size in Sizes) {
                icons.Add(Icon.FromFile(ResourceName, BitmapType.IcoResource, new Size(size, size)));
            }

            window.Icons = icons;
        } catch (IOException error) {
            Log.ForContext(typeof(WindowIcon)).Warning(error, "The program's icon can't be read, so its window has none");
        } finally {
            // The window keeps its own copies.
            icons.ForEach(icon => icon.Dispose());
        }
    }
}
