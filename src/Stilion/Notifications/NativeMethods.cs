using System.Runtime.InteropServices;

namespace Oire.Stilion.Notifications;

/// <summary>The Win32 functions that say whether the user is in Stilion or in another application.</summary>
internal static partial class NativeMethods {
    /// <summary>
    /// Whether the foreground window is one of this process's: a main window or a dialog of one, a system one
    /// such as Open among them.
    /// </summary>
    internal static bool IsForegroundOurs() =>
        GetWindowThreadProcessId(GetForegroundWindow(), out var processId) != 0 && processId == Environment.ProcessId;

    /// <summary>Whether the foreground window is <paramref name="window"/> itself, no dialog of its own over it.</summary>
    internal static bool IsForeground(nint window) => window != 0 && GetForegroundWindow() == window;

    /// <summary><c>GetForegroundWindow</c> (<c>WinUser.h</c>): the window the user works in, or 0 while there's none.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetForegroundWindow();

    /// <summary>
    /// <c>GetWindowThreadProcessId</c> (<c>WinUser.h</c>): the thread that made the window, 0 for no window, and
    /// its process in <paramref name="processId"/>.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}
