using System.Runtime.InteropServices;
using Oire.Stilion.Coloring.Tom;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Interop;

/// <summary>
/// The Win32 functions more than one area of the app calls: messages to a window, such as the text
/// control or the explorer's tree, the focus and the caret, comctl32's window subclasses (the
/// editor's, the explorer's rename field's), a library that has to stay loaded and creating a COM object. Each area's
/// own functions stay in a <c>NativeMethods</c> of its own.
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

    /// <summary>
    /// <c>SendMessageW</c> (<c>WinUser.h</c>), for a message that writes a <c>POINT</c> or a
    /// <c>POINTL</c> to the pointer in <c>lParam</c>, such as a RichEdit control's
    /// <c>EM_GETSCROLLPOS</c>. Named apart from the overload that takes a point in, which C# can't
    /// tell from this one.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessageForPoint(nint hWnd, int msg, nint wParam, out PointL lParam);

    /// <summary>
    /// <c>SendMessageW</c> (<c>WinUser.h</c>), for a message that writes a <c>POINTL</c> to the
    /// pointer in <c>wParam</c>, such as a RichEdit control's <c>EM_POSFROMCHAR</c>.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, out PointL wParam, nint lParam);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a message that writes a <c>RECT</c> to the pointer in <c>lParam</c>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, out RectL lParam);

    /// <summary>
    /// <c>SendMessageW</c> (<c>WinUser.h</c>), for a message that writes a 32-bit value to each of
    /// the pointers in <c>wParam</c> and <c>lParam</c>, such as <c>EM_GETSEL</c>.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, out int wParam, out int lParam);

    /// <summary><c>GetFocus</c> (<c>WinUser.h</c>): the window of the calling thread that has the keyboard focus, or 0.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetFocus();

    /// <summary>
    /// <c>GetCaretPos</c> (<c>WinUser.h</c>): where the calling thread's caret is, in its window's
    /// client coordinates; false when the thread has no caret.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCaretPos(out PointL point);

    /// <summary><c>GetWindowLongPtrW</c> (<c>WinUser.h</c>): one of the window's values, such as its style.</summary>
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetWindowLongPtr(nint hWnd, int index);

    /// <summary><c>SetWindowLongPtrW</c> (<c>WinUser.h</c>): changes one of the window's values, and gives the one before.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SetWindowLongPtr(nint hWnd, int index, nint value);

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

    /// <summary>
    /// <c>CoCreateInstance</c> (<c>combaseapi.h</c>): creates the COM object <paramref name="classId"/>
    /// names and returns its <paramref name="interfaceId"/> interface.
    /// </summary>
    [LibraryImport("ole32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int CoCreateInstance(
        in Guid classId,
        nint outer,
        uint classContext,
        in Guid interfaceId,
        out nint instance
    );

    /// <summary>
    /// <c>GlobalMemoryStatusEx</c> (<c>sysinfoapi.h</c>): how much of the computer's memory is in use and free. The
    /// structure's size must be set first.
    /// </summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GlobalMemoryStatus(ref MemoryStatus status);

    /// <summary>
    /// <c>GetModuleHandleExW</c> (<c>libloaderapi.h</c>): the library loaded under
    /// <paramref name="moduleName"/>, and what <paramref name="flags"/> (<see cref="ModuleHandleFlag"/>) does with it.
    /// </summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleExW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetModuleHandleEx(uint flags, string moduleName, out nint module);
}
