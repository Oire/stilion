using System.Runtime.InteropServices;

namespace Oire.Stilion.Services.Associations;

/// <summary>The Win32 functions that say what a program is called and tell the shell of changed associations.</summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>AssocQueryStringW</c> (<c>Shlwapi.h</c>): a text about the ProgID or the executable
    /// <paramref name="association"/>, written to <paramref name="text"/> with a null character at its end.
    /// </summary>
    /// <param name="flags"><c>ASSOCF_</c> flags (<see cref="Utils.Constants.AssociationQuery"/>).</param>
    /// <param name="kind">Which text, an <c>ASSOCSTR_</c> value.</param>
    /// <param name="association">The ProgID, or the executable's name.</param>
    /// <param name="verb">The verb; its default one when null.</param>
    /// <param name="text">Where the text goes.</param>
    /// <param name="length">How many characters fit, and then how many were written.</param>
    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int AssocQueryString(
        uint flags,
        int kind,
        string association,
        string? verb,
        [Out] char[] text,
        ref uint length
    );

    /// <summary><c>SHChangeNotify</c> (<c>ShlObj_core.h</c>): tells the shell of a change, such as <see cref="Utils.Constants.ShellChange"/>.</summary>
    [LibraryImport("shell32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial void SHChangeNotify(int change, uint flags, nint firstItem, nint secondItem);
}
