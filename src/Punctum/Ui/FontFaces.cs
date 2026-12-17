using System.Runtime.InteropServices;
using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Ui;

/// <summary>
/// The font faces installed on Windows, through GDI's <c>EnumFontFamiliesExW</c>: whether the editor
/// can show text in the face the settings name.
/// </summary>
/// <remarks>
/// WxKit's next release has <c>FontEnumerator.IsValidFaceName</c> (trypsynth/wxkit#41), which does
/// this; then this class, and its interop, go. Answers are kept, since faces are rarely installed
/// while the app runs. Every member must be called on the GUI thread.
/// </remarks>
internal static unsafe class FontFaces {
    private static readonly Dictionary<string, bool> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a face named <paramref name="faceName"/> is installed; case is ignored, as GDI ignores it.</summary>
    /// <param name="faceName">The face's name, such as <c>Cascadia Mono</c>.</param>
    public static bool IsInstalled(string faceName) {
        ArgumentNullException.ThrowIfNull(faceName);

        // A LOGFONTW holds 31 characters and the null after them.
        if (String.IsNullOrWhiteSpace(faceName) || faceName.Length >= Gdi.FaceSize) {
            return false;
        }

        if (!Known.TryGetValue(faceName, out var isInstalled)) {
            isInstalled = Find(faceName);
            Known.Add(faceName, isInstalled);
        }

        return isInstalled;
    }

    /// <summary>Asks GDI for fonts of <paramref name="faceName"/>, in any character set.</summary>
    private static bool Find(string faceName) {
        LogFontW font = default;
        font.CharSet = Gdi.DefaultCharSet;
        faceName.AsSpan().CopyTo(new Span<char>(font.FaceName, Gdi.FaceSize));

        var screen = NativeMethods.GetDC(0);
        if (screen == 0) {
            return false;
        }

        try {
            var found = 0;
            _ = NativeMethods.EnumFontFamiliesExW(screen, &font, &OnFont, (nint)(&found), 0);
            return found != 0;
        } finally {
            _ = NativeMethods.ReleaseDC(0, screen);
        }
    }

    /// <summary>One font of the face: notes it was found, and stops the enumeration.</summary>
    [UnmanagedCallersOnly]
    private static int OnFont(LogFontW* font, void* metrics, uint type, nint parameter) {
        *(int*)parameter = 1;
        return 0;
    }
}
