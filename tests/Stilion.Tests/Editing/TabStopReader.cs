using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Editing;

/// <summary>
/// Reads how wide a tab is in an editor page from where RichEdit draws the text, since nothing gives
/// the tab stop back, and how wide it should be. Every member must be called on the GUI thread.
/// </summary>
internal static class TabStopReader {
    /// <summary>
    /// How much a tab's width drawn and its columns measured may differ, in pixels: each position
    /// RichEdit gives is rounded.
    /// </summary>
    public const int Tolerance = 2;

    /// <summary>How wide the tab the page's text starts with is drawn, in pixels.</summary>
    public static int ReadWidth(EditorPage page) {
        InteropMethods.SendMessage(page.Editor.NativeHandle, RichEdit.EmPosFromChar, out var tab, 0);
        InteropMethods.SendMessage(page.Editor.NativeHandle, RichEdit.EmPosFromChar, out var next, 1);
        return next.X - tab.X;
    }

    /// <summary>How wide <paramref name="columns"/> spaces are in the page's font, in pixels.</summary>
    public static int WidthOf(EditorPage page, int columns) {
        using Font font = new(
            page.TextFont.Size,
            FontFamily.Teletype,
            FontStyle.Normal,
            FontWeight.Normal,
            faceName: page.TextFont.FaceName
        );
        using ClientDC context = new(page.Editor);
        context.Font = font;
        return context.GetTextExtent(new string(' ', columns)).Width;
    }
}
