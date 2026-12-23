using System.Runtime.InteropServices;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Interop;

/// <summary>Windows' RichEdit, <c>msftedit.dll</c>, which wxWidgets loads for its first text control.</summary>
internal static class RichEditLibrary {
    private const string Name = "msftedit.dll";

    /// <summary>
    /// Keeps RichEdit loaded until the process ends, whatever wxWidgets does. Call it before the first text
    /// control.
    /// </summary>
    /// <remarks>
    /// wxWidgets unloads it once its loop has ended (wxWidgets/wxWidgets#27618). Another program, such as a screen
    /// reader, may hold an editor's text then, through UI Automation or <c>OBJID_NATIVEOM</c>, and COM lets go
    /// of it only as the GUI thread leaves COM, later: it would call into a library that is gone. COM catches that
    /// crash, but Windows reports it, which keeps the process for seconds. .NET leaves COM as it ends under the JIT,
    /// so the Debug build and the tests crashed; under Native AOT it never does.
    /// </remarks>
    /// <returns>Whether it stays; when it doesn't, wxWidgets couldn't load it either.</returns>
    public static bool KeepLoaded() =>
        NativeLibrary.TryLoad(Name, typeof(RichEditLibrary).Assembly, DllImportSearchPath.System32, out _)
        && NativeMethods.GetModuleHandleEx(ModuleHandleFlag.Pin, Name, out _);
}
