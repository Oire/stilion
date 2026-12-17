using System.Runtime.InteropServices;

namespace Oire.Punctum.Services.Shell;

/// <summary>The Win32 functions the Recycle Bin calls to reach the shell.</summary>
internal static partial class NativeMethods {
    /// <summary><c>CLSCTX_INPROC_SERVER</c> (<c>wtypesbase.h</c>): the object lives in this process.</summary>
    internal const uint ClassContextInProcessServer = 0x1;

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
