using System.Runtime.InteropServices;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// The Win32 functions the coloring calls on the text control, and the comctl32 ones that subclass
/// its window.
/// </summary>
internal static partial class NativeMethods {
    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a message that writes a pointer to <c>lParam</c>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, out nint lParam);

    /// <summary>
    /// <c>SendMessageW</c> (<c>WinUser.h</c>), for a message that takes a <c>POINTL*</c> in
    /// <c>lParam</c>.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, in PointL lParam);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a message that takes a string in <c>lParam</c>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, string lParam);

    /// <summary>
    /// <c>SetWindowSubclass</c> (<c>CommCtrl.h</c>, comctl32): puts <paramref name="subclassProc"/>
    /// in front of the window's procedure, under <paramref name="subclassId"/>.
    /// </summary>
    [LibraryImport("comctl32.dll", EntryPoint = "SetWindowSubclass")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool SetWindowSubclass(
        nint hWnd,
        delegate* unmanaged[Stdcall]<nint, int, nint, nint, nuint, nuint, nint> subclassProc,
        nuint subclassId,
        nuint referenceData
    );

    /// <summary><c>GetWindowSubclass</c> (<c>CommCtrl.h</c>, comctl32): whether the subclass is in place.</summary>
    [LibraryImport("comctl32.dll", EntryPoint = "GetWindowSubclass")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool GetWindowSubclass(
        nint hWnd,
        delegate* unmanaged[Stdcall]<nint, int, nint, nint, nuint, nuint, nint> subclassProc,
        nuint subclassId,
        out nuint referenceData
    );

    /// <summary><c>RemoveWindowSubclass</c> (<c>CommCtrl.h</c>, comctl32): takes the subclass away again.</summary>
    [LibraryImport("comctl32.dll", EntryPoint = "RemoveWindowSubclass")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool RemoveWindowSubclass(
        nint hWnd,
        delegate* unmanaged[Stdcall]<nint, int, nint, nint, nuint, nuint, nint> subclassProc,
        nuint subclassId
    );

    /// <summary>
    /// <c>DefSubclassProc</c> (<c>CommCtrl.h</c>, comctl32): passes a message on to the next
    /// subclass, or to the window's own procedure.
    /// </summary>
    [LibraryImport("comctl32.dll", EntryPoint = "DefSubclassProc")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint DefSubclassProc(nint hWnd, int msg, nint wParam, nint lParam);
}
