using System.Runtime.InteropServices;

namespace Oire.Stilion.Services.Shell;

/// <summary>The Win32 functions the Recycle Bin calls to reach the shell.</summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>SHCreateItemFromParsingName</c> (<c>ShObjIdl_core.h</c>): the shell item of a path, as the
    /// <paramref name="interfaceId"/> interface.
    /// </summary>
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int SHCreateItemFromParsingName(
        string path,
        nint bindContext,
        in Guid interfaceId,
        out nint item
    );
}
