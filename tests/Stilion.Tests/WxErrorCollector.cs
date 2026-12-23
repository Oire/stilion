using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests;

/// <summary>
/// Takes what wxWidgets logs on the GUI thread, for the whole run. Otherwise it shows each error in a dialog of its
/// own, at the next idle time, and a test waits behind it for ever, since nobody is there to close it.
/// </summary>
/// <remarks>
/// It logs one when another program has the clipboard open for longer than it tries, "Failed to put data on the
/// clipboard", though WxKit's call says so too, by returning false. WxKit has this for its own use and offers no way
/// to ask for it, so its native library is called here directly; the entry points are those of the pinned version.
/// </remarks>
internal static unsafe partial class WxErrorCollector {
    /// <summary>The native part of WxKit, by the name WxKit loads it.</summary>
    private const string Library = "wxkitnative";

    private static nint _capture;

    /// <summary>Starts taking them. Once, on the GUI thread, before the first test.</summary>
    /// <exception cref="InvalidOperationException">WxKit's library couldn't do it.</exception>
    public static void Start() {
        _capture = CreateCapture();
        if (_capture == 0) {
            throw new InvalidOperationException("wxWidgets' errors can't be taken, so each would show a dialog.");
        }
    }

    /// <summary>The errors and warnings wxWidgets logged since the last call, a line each; empty for none.</summary>
    /// <remarks>Call it on the GUI thread.</remarks>
    public static string Take() {
        var text = GetText(_capture);
        // Deleting it gives wxWidgets its dialog back, until the next one.
        DeleteCapture(_capture);
        Start();
        if (text == null) {
            return "";
        }

        try {
            // A length in UTF-16 units, then the units.
            return new string((char*)(text + 1), 0, checked((int)*text));
        } finally {
            FreeText(text);
        }
    }

    [LibraryImport(Library, EntryPoint = "wxk_LogCapture_New")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial nint CreateCapture();

    [LibraryImport(Library, EntryPoint = "wxk_LogCapture_GetText")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial nint* GetText(nint capture);

    [LibraryImport(Library, EntryPoint = "wxk_LogCapture_Delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial void DeleteCapture(nint capture);

    [LibraryImport(Library, EntryPoint = "wxk_String_Free")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial void FreeText(nint* text);
}
