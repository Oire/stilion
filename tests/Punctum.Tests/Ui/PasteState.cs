using System.Diagnostics;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// What a paste into a RichEdit text control depends on, read at one moment: the clipboard, and
/// the control's state. A paste test that fails puts it in its message.
/// </summary>
/// <param name="ClipboardHasText">Whether the clipboard holds text.</param>
/// <param name="ClipboardHasRichText">Whether the clipboard holds rich text (<c>CF_RTF</c>).</param>
/// <param name="ClipboardOpenedBy">The process that has the clipboard open, or null when it's closed.</param>
/// <param name="CanPaste">
/// Whether the control can paste anything on the clipboard, which wxWidgets asks before it pastes.
/// </param>
/// <param name="CanPasteText">Whether the control can paste the clipboard's text (<c>EM_CANPASTE</c>).</param>
/// <param name="IsEditable">Whether the control isn't read-only.</param>
/// <param name="EventMask">The control's event mask (<c>EM_GETEVENTMASK</c>), in hexadecimal.</param>
/// <param name="TextLimit">The most characters the control takes (<c>EM_GETLIMITTEXT</c>).</param>
/// <param name="TextLength">How many characters the control holds.</param>
/// <param name="IsFrozen">Whether the control's TOM document is frozen, so it doesn't redraw.</param>
/// <param name="CanUndo">Whether the control has anything to undo.</param>
internal sealed record PasteState(
    bool ClipboardHasText,
    bool ClipboardHasRichText,
    string? ClipboardOpenedBy,
    bool CanPaste,
    bool CanPasteText,
    bool IsEditable,
    string EventMask,
    int TextLimit,
    int TextLength,
    bool IsFrozen,
    bool CanUndo
) {
    /// <summary>
    /// The name RichEdit registers its rich text clipboard format under (<c>CF_RTF</c>,
    /// <c>richedit.h</c>).
    /// </summary>
    internal const string RichTextFormat = "Rich Text Format";

    /// <summary>
    /// <c>EM_CANPASTE</c> (<c>richedit.h</c>, <c>WM_USER + 50</c>): nonzero when the control can
    /// paste the clipboard format in <c>wParam</c>.
    /// </summary>
    private const int EmCanPaste = RichEdit.WmUser + 50;

    /// <summary><c>EM_GETLIMITTEXT</c> (<c>WinUser.h</c>): the most characters the control takes.</summary>
    private const int EmGetLimitText = 0x00D5;

    /// <summary>
    /// Reads the clipboard and <paramref name="control"/>, a <c>MultiLine</c> <c>Rich2</c> text
    /// control.
    /// </summary>
    public static PasteState Read(TextCtrl control) {
        ArgumentNullException.ThrowIfNull(control);

        var handle = control.NativeHandle;
        using var colorizer = TomColorizer.Attach(control);
        return new PasteState(
            Clipboard.HasText,
            Clipboard.HasData(DataFormat.Named(RichTextFormat)),
            FindClipboardOpener(),
            control.CanPaste,
            TomNativeMethods.SendMessage(handle, EmCanPaste, ClipboardFormat.UnicodeText, 0) != 0,
            control.IsEditable,
            $"0x{TomNativeMethods.SendMessage(handle, RichEdit.EmGetEventMask, 0, 0):X8}",
            (int)TomNativeMethods.SendMessage(handle, EmGetLimitText, 0, 0),
            control.LastPosition,
            colorizer.IsFrozen,
            control.CanUndo
        );
    }

    /// <summary>The name and id of the process whose window has the clipboard open, or null when none has.</summary>
    private static string? FindClipboardOpener() {
        var window = NativeMethods.GetOpenClipboardWindow();
        if (window == 0) {
            return null;
        }

        NativeMethods.GetWindowThreadProcessId(window, out var processId);
        try {
            using var process = Process.GetProcessById((int)processId);
            return $"{process.ProcessName} ({processId})";
        } catch (ArgumentException) {
            return $"process {processId}, gone";
        }
    }
}
