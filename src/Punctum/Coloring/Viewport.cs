using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Coloring;

/// <summary>
/// The lines of a RichEdit text control that are in view, read from the control itself: wxWidgets
/// has no first-visible-line API for a text control.
/// </summary>
/// <remarks>
/// Every member must be called on the GUI thread. Lines are the control's: with
/// <c>DontWrap</c>, one per line of the text.
/// </remarks>
/// <param name="control">A <c>MultiLine</c> <c>Rich2</c> text control.</param>
internal sealed class Viewport(TextCtrl control) {
    /// <summary>
    /// How many lines past each edge of the view are colored too, so a short scroll shows colored
    /// lines at once.
    /// </summary>
    public const int Margin = 50;

    private readonly TextCtrl control = control ?? throw new ArgumentNullException(nameof(control));

    /// <summary>The first line in view, counted from 0 (<c>EM_GETFIRSTVISIBLELINE</c>).</summary>
    public int FirstVisibleLine =>
        (int)NativeMethods.SendMessage(control.NativeHandle, RichEdit.EmGetFirstVisibleLine, 0, 0);

    /// <summary>
    /// The last line in view, counted from 0: the line of the character nearest the bottom left
    /// corner of the client area (<c>EM_CHARFROMPOS</c>, then <c>EM_EXLINEFROMCHAR</c>, which
    /// takes positions past 64K). When the text ends above the bottom, that's the last line.
    /// </summary>
    public int LastVisibleLine {
        get {
            var handle = control.NativeHandle;
            PointL bottomLeft = new(0, Math.Max(0, control.ClientSize.Height - 1));
            var character = NativeMethods.SendMessage(handle, RichEdit.EmCharFromPos, 0, in bottomLeft);
            return (int)NativeMethods.SendMessage(handle, RichEdit.EmExLineFromChar, 0, character);
        }
    }

    /// <summary>
    /// The lines to keep colored: the lines in view and <see cref="Margin"/> more on each side,
    /// within the document.
    /// </summary>
    /// <param name="lineCount">How many lines the document has; at least 1.</param>
    public LineRange GetLines(int lineCount) {
        ArgumentOutOfRangeException.ThrowIfLessThan(lineCount, 1);

        var first = Math.Clamp(FirstVisibleLine - Margin, 0, lineCount - 1);
        var last = Math.Clamp(LastVisibleLine + Margin, first, lineCount - 1);
        return new LineRange(first, last);
    }
}
