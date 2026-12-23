using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Everything the user's clipboard held, format by format, so a test that puts its own content there
/// puts all of it back (<see cref="TestClipboard.With"/>): text, rich text, HTML, files copied in File
/// Explorer, pictures as device-independent bitmaps, and any other format kept in global memory.
/// </summary>
/// <remarks>
/// A format Windows keeps as a GDI handle rather than global memory (a bitmap handle, a metafile, a
/// palette, an owner-drawn or private format) can't be copied byte for byte and isn't put back;
/// Windows makes a device-independent bitmap of a bitmap on request, and that is kept. A format
/// rendered on request is rendered as it's read. OLE's own formats, which point at the live object
/// of the program that copied (<c>DataObject</c>, <c>Ole Private Data</c>), aren't put back either:
/// put back, they would point at an object that's gone, and every program that reads the clipboard
/// through OLE, screen readers among them, would wait minutes for it.
/// </remarks>
internal sealed class ClipboardSnapshot {
    /// <summary><c>CF_BITMAP</c> (<c>WinUser.h</c>): a bitmap handle.</summary>
    private const uint FormatBitmap = 2;

    /// <summary><c>CF_METAFILEPICT</c> (<c>WinUser.h</c>): global memory holding a metafile handle.</summary>
    private const uint FormatMetafilePicture = 3;

    /// <summary><c>CF_PALETTE</c> (<c>WinUser.h</c>): a palette handle.</summary>
    private const uint FormatPalette = 9;

    /// <summary><c>CF_ENHMETAFILE</c> (<c>WinUser.h</c>): an enhanced metafile handle.</summary>
    private const uint FormatEnhancedMetafile = 14;

    /// <summary><c>CF_OWNERDISPLAY</c> (<c>WinUser.h</c>), the first of the display formats, which run to <c>CF_DSPENHMETAFILE</c>.</summary>
    private const uint FormatOwnerDisplay = 0x0080;

    /// <summary><c>CF_DSPENHMETAFILE</c> (<c>WinUser.h</c>), the last of the display formats.</summary>
    private const uint FormatDisplayEnhancedMetafile = 0x008E;

    /// <summary><c>CF_PRIVATEFIRST</c> (<c>WinUser.h</c>), the first private format, after which come the GDI object formats.</summary>
    private const uint FormatPrivateFirst = 0x0200;

    /// <summary><c>CF_GDIOBJLAST</c> (<c>WinUser.h</c>), the last GDI object format.</summary>
    private const uint FormatGdiObjectLast = 0x03FF;

    /// <summary><c>GMEM_MOVEABLE</c> (<c>WinBase.h</c>): what clipboard memory must be.</summary>
    private const uint MoveableMemory = 0x0002;

    /// <summary>OLE's formats that point at the live object of the program that copied.</summary>
    private static readonly string[] OleObjectFormats = ["DataObject", "Ole Private Data", "OleClipboardPersistOnFlush"];

    private readonly List<(uint Format, byte[] Bytes)> formats;

    private ClipboardSnapshot(List<(uint Format, byte[] Bytes)> formats) => this.formats = formats;

    /// <summary>The formats kept, in the order the clipboard listed them.</summary>
    public IReadOnlyList<uint> Formats => [.. formats.Select(format => format.Format)];

    /// <summary>
    /// Reads every format the clipboard holds, opening it for <paramref name="owner"/>; null when
    /// another program has it open, to try again.
    /// </summary>
    public static ClipboardSnapshot? TryTake(nint owner) {
        if (!NativeMethods.OpenClipboard(owner)) {
            return null;
        }

        try {
            List<(uint Format, byte[] Bytes)> formats = [];
            for (var format = NativeMethods.EnumClipboardFormats(0); format != 0; format = NativeMethods.EnumClipboardFormats(format)) {
                if (IsHandleFormat(format) || IsOleObjectFormat(format) || ReadGlobal(NativeMethods.GetClipboardData(format)) is not { } bytes) {
                    continue;
                }

                formats.Add((format, bytes));
            }

            return new ClipboardSnapshot(formats);
        } finally {
            NativeMethods.CloseClipboard();
        }
    }

    /// <summary>
    /// Puts back every format kept, emptying the clipboard first, opening it for
    /// <paramref name="owner"/>, which must be a window: with none, Windows refuses the data.
    /// </summary>
    /// <returns>Whether it was put back; false when another program has the clipboard open, to try again.</returns>
    public bool TryRestore(nint owner) {
        if (!NativeMethods.OpenClipboard(owner)) {
            return false;
        }

        try {
            if (!NativeMethods.EmptyClipboard()) {
                return false;
            }

            foreach (var (format, bytes) in formats) {
                var memory = NativeMethods.GlobalAlloc(MoveableMemory, (nuint)Math.Max(bytes.Length, 1));
                if (memory == 0) {
                    return false;
                }

                var pointer = NativeMethods.GlobalLock(memory);
                if (pointer == 0) {
                    NativeMethods.GlobalFree(memory);
                    return false;
                }

                Marshal.Copy(bytes, 0, pointer, bytes.Length);
                NativeMethods.GlobalUnlock(memory);
                // The clipboard owns the memory once it's taken.
                if (NativeMethods.SetClipboardData(format, memory) == 0) {
                    NativeMethods.GlobalFree(memory);
                    return false;
                }
            }

            return true;
        } finally {
            NativeMethods.CloseClipboard();
        }
    }

    /// <summary>Whether <paramref name="format"/> is kept as a handle that isn't global memory.</summary>
    private static bool IsHandleFormat(uint format) =>
        format is FormatBitmap or FormatMetafilePicture or FormatPalette or FormatEnhancedMetafile
            or >= FormatOwnerDisplay and <= FormatDisplayEnhancedMetafile
            or >= FormatPrivateFirst and <= FormatGdiObjectLast;

    /// <summary>Whether <paramref name="format"/> is one of OLE's that point at a live object (<see cref="OleObjectFormats"/>).</summary>
    private static bool IsOleObjectFormat(uint format) {
        // Registered formats start at 0xC000; the standard ones below it have no name.
        if (format < 0xC000) {
            return false;
        }

        var name = new char[256];
        var length = NativeMethods.GetClipboardFormatName(format, name, name.Length);
        return length > 0 && OleObjectFormats.Contains(new string(name, 0, length), StringComparer.Ordinal);
    }

    /// <summary>The bytes of the global memory <paramref name="memory"/>; null when there are none to read.</summary>
    private static byte[]? ReadGlobal(nint memory) {
        if (memory == 0) {
            return null;
        }

        var size = NativeMethods.GlobalSize(memory);
        var pointer = NativeMethods.GlobalLock(memory);
        if (pointer == 0) {
            return null;
        }

        try {
            var bytes = new byte[(int)size];
            Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return bytes;
        } finally {
            NativeMethods.GlobalUnlock(memory);
        }
    }
}
