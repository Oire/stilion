using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// The Win32 functions the accessibility tests call.
/// </summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>SetWinEventHook</c> (<c>WinUser.h</c>). <paramref name="callback"/> is a
    /// <see cref="WinEventProc"/>'s function pointer, which must stay alive until the hook goes.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SetWinEventHook(
        uint eventMin,
        uint eventMax,
        nint module,
        nint callback,
        uint processId,
        uint threadId,
        uint flags
    );

    /// <summary><c>NotifyWinEvent</c> (<c>WinUser.h</c>): raises a WinEvent for an object of <paramref name="window"/>.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial void NotifyWinEvent(uint eventType, nint window, int objectId, int childId);

    /// <summary><c>UnhookWinEvent</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnhookWinEvent(nint hook);

    /// <summary>
    /// <c>AccessibleObjectFromWindow</c> (<c>oleacc.h</c>): the MSAA object <paramref name="objectId"/>
    /// of the window, as a screen reader asks for it, AddRef'd.
    /// </summary>
    [LibraryImport("oleacc.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int AccessibleObjectFromWindow(nint window, int objectId, in Guid iid, out nint accessible);
}
