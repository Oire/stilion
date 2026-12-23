using System.Runtime.InteropServices;
using Serilog;

namespace Oire.Stilion.Services;

/// <summary>
/// Takes what wxWidgets logs as an error, until the process ends. Otherwise it shows each in a dialog of its own, at
/// the next idle time: technical, in English, and beside whatever Stilion says.
/// </summary>
/// <remarks>
/// <para>
/// It logs one when another program has the clipboard open for longer than it tries, "Failed to put data on the
/// clipboard", though WxKit's call says so too, by returning false. So Stilion tells the user what a call that
/// failed means to them, and these go to its log.
/// </para>
/// <para>
/// WxKit has this for its own use and offers no way to ask for it (trypsynth/wxkit#70), so its native library is
/// called here directly; the entry points are those of the pinned version. Every member must be called on the GUI
/// thread.
/// </para>
/// </remarks>
internal static unsafe partial class WxErrorCollector {
    /// <summary>The native part of WxKit, by the name WxKit loads it.</summary>
    private const string Library = "wxkitnative";

    private static nint _capture;

    /// <summary>Starts taking them, once, before the first window. False when it can't, and wxWidgets shows them.</summary>
    public static bool Start() {
        _capture = CreateCapture();
        return _capture != 0;
    }

    /// <summary>Writes what <see cref="Take"/> gives to the log. The app calls it at each idle time.</summary>
    public static void WriteToLog() {
        if (Take() is { Length: > 0 } errors) {
            Log.Warning("wxWidgets reported: {Errors}", errors);
        }
    }

    /// <summary>The errors and warnings wxWidgets logged since the last call, a line each; empty for none.</summary>
    public static string Take() {
        if (_capture == 0) {
            return "";
        }

        var text = GetText(_capture);
        // Also drops what it kept that is neither. Deleting it gives wxWidgets its dialog back, until the next one.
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
