using System.Runtime.InteropServices;

namespace Oire.Punctum.Tests.Editing;

/// <summary>The Win32 functions the editing tests call: OLE's drop target of a window.</summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>GetPropW</c> (<c>WinUser.h</c>): the window property named <paramref name="name"/>, or 0
    /// when the window has none.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetProp(nint window, string name);
}
