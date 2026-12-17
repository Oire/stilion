using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Coloring;

/// <summary>
/// The text lines of a RichEdit text control that are in view, read from the control itself, since
/// wxWidgets has no first-visible-line API for a text control, and counted as the file counts them.
/// </summary>
/// <remarks>
/// <para>
/// RichEdit's line messages count display lines: a wrapped line is two or more of them, and so is
/// a line holding a soft line break (VT). So the first and last display lines in view are taken to
/// character positions, and those to the text's lines through <paramref name="lines"/>, which
/// splits at <c>\n</c> alone, as the tokenizer does (<c>docs/spikes/coloring.md</c>, "Soft line
/// breaks").
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
/// <param name="control">A <c>MultiLine</c> <c>Rich2</c> text control.</param>
/// <param name="lines">The lines of the text the control holds, kept up to date with each edit.</param>
internal sealed class Viewport(TextCtrl control, LineMap lines) {
    /// <summary>
    /// How many lines past each edge of the view are colored too, so a short scroll shows colored
    /// lines at once.
    /// </summary>
    public const int Margin = 50;

    private readonly TextCtrl control = control ?? throw new ArgumentNullException(nameof(control));
    private readonly LineMap lines = lines ?? throw new ArgumentNullException(nameof(lines));

    /// <summary>
    /// The first display line in view, counted from 0 (<c>EM_GETFIRSTVISIBLELINE</c>): a wrapped line
    /// or a soft line break counts as more than one. The cheapest way to tell whether the view moved
    /// up or down; never shown to the user.
    /// </summary>
    public int FirstVisibleDisplayLine =>
        (int)NativeMethods.SendMessage(control.NativeHandle, RichEdit.EmGetFirstVisibleLine, 0, 0);

    /// <summary>The first text line in view, counted from 0, even when only part of it shows.</summary>
    public int FirstVisibleLine => GetLine(FirstVisibleCharacter);

    /// <summary>
    /// The last text line in view, counted from 0: the line of the character nearest the bottom left
    /// corner of the client area (<c>EM_CHARFROMPOS</c>). When the text ends above the bottom,
    /// that's the last line.
    /// </summary>
    public int LastVisibleLine {
        get {
            PointL bottomLeft = new(0, Math.Max(0, control.ClientSize.Height - 1));
            var character = NativeMethods.SendMessage(control.NativeHandle, RichEdit.EmCharFromPos, 0, in bottomLeft);
            return GetLine((int)character);
        }
    }

    /// <summary>
    /// The first character of the first display line in view: <c>EM_GETFIRSTVISIBLELINE</c>, then
    /// <c>EM_LINEINDEX</c>. Right after an edit, RichEdit may not have laid that line out yet, and
    /// <c>EM_LINEINDEX</c> gives -1 (CLAUDE.md); then it's the character nearest the top left corner
    /// of the client area (<c>EM_CHARFROMPOS</c>), which is on the same line.
    /// </summary>
    private int FirstVisibleCharacter {
        get {
            var handle = control.NativeHandle;
            var displayLine = NativeMethods.SendMessage(handle, RichEdit.EmGetFirstVisibleLine, 0, 0);
            var character = NativeMethods.SendMessage(handle, RichEdit.EmLineIndex, displayLine, 0);
            if (character >= 0) {
                return (int)character;
            }

            PointL topLeft = new(0, 0);
            return (int)NativeMethods.SendMessage(handle, RichEdit.EmCharFromPos, 0, in topLeft);
        }
    }

    /// <summary>
    /// The lines to keep colored: the lines in view and <see cref="Margin"/> more on each side,
    /// within the document.
    /// </summary>
    /// <param name="lineCount">How many lines the document has; at least 1.</param>
    public LineRange GetLines(int lineCount) => WithMargin(GetVisibleLines(lineCount), lineCount);

    /// <summary>
    /// The lines in view, from <see cref="FirstVisibleLine"/> to <see cref="LastVisibleLine"/>,
    /// within the document.
    /// </summary>
    /// <param name="lineCount">How many lines the document has; at least 1.</param>
    public LineRange GetVisibleLines(int lineCount) {
        ArgumentOutOfRangeException.ThrowIfLessThan(lineCount, 1);

        var first = Math.Clamp(FirstVisibleLine, 0, lineCount - 1);
        var last = Math.Clamp(LastVisibleLine, first, lineCount - 1);
        return new LineRange(first, last);
    }

    /// <summary>
    /// <paramref name="lines"/> and <see cref="Margin"/> more on each side, within the document.
    /// </summary>
    /// <param name="lines">Lines of the document, such as <see cref="GetVisibleLines"/> gives.</param>
    /// <param name="lineCount">How many lines the document has; more than <paramref name="lines"/>' last.</param>
    public static LineRange WithMargin(LineRange lines, int lineCount) {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lines.Last, lineCount, nameof(lines));

        return new LineRange(Math.Max(0, lines.First - Margin), Math.Min(lineCount - 1, lines.Last + Margin));
    }

    /// <summary>
    /// Scrolls the view so that text line <paramref name="line"/> starts at its top, or as near the
    /// top as the end of the text lets it (<c>EM_LINESCROLL</c>). The selection stays as it is.
    /// </summary>
    /// <param name="line">The text line, counted from 0.</param>
    public void ScrollToLine(int line) {
        var handle = control.NativeHandle;
        var start = lines.GetLineStart(Math.Clamp(line, 0, lines.LineCount - 1));
        // EM_EXLINEFROMCHAR goes from characters to display lines even where they aren't laid out yet.
        var target = NativeMethods.SendMessage(handle, RichEdit.EmExLineFromChar, 0, start);
        var first = NativeMethods.SendMessage(handle, RichEdit.EmGetFirstVisibleLine, 0, 0);
        if (target != first) {
            NativeMethods.SendMessage(handle, RichEdit.EmLineScroll, 0, target - first);
        }
    }

    /// <summary>
    /// The text line of <paramref name="character"/>, a position the control gave, kept inside the
    /// text: for a moment the control may hold text the lines don't know of yet.
    /// </summary>
    private int GetLine(int character) => lines.GetLine(Math.Clamp(character, 0, lines.Length));
}
