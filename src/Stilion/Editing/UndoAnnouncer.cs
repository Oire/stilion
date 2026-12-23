using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Utils.Constants;
using Oire.Stilion.Ui;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Editing;

/// <summary>
/// Says what an undo or a redo changed, which no screen reader says on its own
/// (<c>docs/spikes/coloring.md</c>, "JAWS and NVDA"): text put back is read as itself ("Undo:
/// hello."), text taken away as "Undo removed: hello.", a replacement as "Undo: hello replaced by
/// world.", and a redo the same with "Redo". With nothing to undo or redo, it says so.
/// </summary>
/// <remarks>
/// <para>
/// It speaks only of undos and redos the app ran (<see cref="EditKind"/>), never of typing or
/// Backspace, which screen readers echo themselves. Text longer than <see cref="MaxShownLength"/>
/// characters, or of more than one line, is cut to its first line's first
/// <see cref="MaxShownLength"/> characters and the number of lines after it. Text of spaces, tabs
/// or line breaks alone, which a screen reader would read as nothing, is said by what it is.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class UndoAnnouncer {
    /// <summary>How many characters of the text an undo or a redo changed are read at most.</summary>
    internal const int MaxShownLength = 80;

    private readonly IAnnouncer announcer;

    /// <summary>Announces through <paramref name="announcer"/>.</summary>
    public UndoAnnouncer(IAnnouncer announcer) {
        ArgumentNullException.ThrowIfNull(announcer);

        this.announcer = announcer;
    }

    /// <summary>
    /// Says what <paramref name="edit"/> changed, when it is an undo or a redo the app ran; says
    /// nothing for any other edit.
    /// </summary>
    public void Announce(EditedEventArgs edit) {
        ArgumentNullException.ThrowIfNull(edit);
        if (edit.Kind == EditKind.Edit) {
            return;
        }

        announcer.Announce(Describe(edit.Kind, edit.Change), AnnouncementPriority.Medium);
    }

    /// <summary>Says there is nothing to undo, when Undo is asked for with nothing to undo.</summary>
    public void AnnounceNothingToUndo() => announcer.Announce(_("Nothing to undo."), AnnouncementPriority.Medium);

    /// <summary>Says there is nothing to redo, when Redo is asked for with nothing to redo.</summary>
    public void AnnounceNothingToRedo() => announcer.Announce(_("Nothing to redo."), AnnouncementPriority.Medium);

    /// <summary>
    /// The sentence that says what <paramref name="change"/>, made by an undo or a redo as
    /// <paramref name="kind"/> says, changed.
    /// </summary>
    /// <param name="kind">An undo or a redo.</param>
    /// <param name="change">What it took away and put back; null when the text stayed the same.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is neither an undo nor a redo.</exception>
    internal static string Describe(EditKind kind, TextChange? change) {
        var isUndo = kind switch {
            EditKind.Undo => true,
            EditKind.Redo => false,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only an undo or a redo is announced."),
        };

        var removed = change?.RemovedText ?? String.Empty;
        var inserted = change?.InsertedText ?? String.Empty;
        if (removed.Length == 0 && inserted.Length == 0) {
            // TRANSLATORS: An undo, or a redo, left the text as it was.
            return isUndo ? _("Undo, the text is the same.") : _("Redo, the text is the same.");
        }

        if (removed.Length == 0) {
            // TRANSLATORS: Said after an undo or a redo that put text back. {0} is the text, or the start of it, or
            // what it is, such as "3 spaces" or "2 line breaks".
            return isUndo ? _("Undo: {0}.", Shorten(inserted)) : _("Redo: {0}.", Shorten(inserted));
        }

        if (inserted.Length == 0) {
            // TRANSLATORS: Said after an undo or a redo that took text away. {0} is the text, or the start of it, or
            // what it is, such as "3 spaces" or "2 line breaks".
            return isUndo ? _("Undo removed: {0}.", Shorten(removed)) : _("Redo removed: {0}.", Shorten(removed));
        }

        return isUndo
            // TRANSLATORS: {0} is the text an undo took away, {1} the text it put in its place. Either may be a
            // phrase such as "3 spaces", so put them where such a phrase needs no other ending.
            ? _("Undo: {0} replaced by {1}.", Shorten(removed), Shorten(inserted))
            // TRANSLATORS: {0} is the text a redo took away, {1} the text it put in its place. Either may be a
            // phrase such as "3 spaces", so put them where such a phrase needs no other ending.
            : _("Redo: {0} replaced by {1}.", Shorten(removed), Shorten(inserted));
    }

    /// <summary>
    /// <paramref name="text"/> as it is read: its first line with anything, cut to
    /// <see cref="MaxShownLength"/> characters, then how many lines with anything come after it; or,
    /// for spaces, tabs and line breaks alone, what they are.
    /// </summary>
    internal static string Shorten(string text) {
        ArgumentNullException.ThrowIfNull(text);

        if (String.IsNullOrWhiteSpace(text)) {
            return DescribeWhiteSpace(text);
        }

        var lines = text.Split(ControlText.LineBreak)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();
        var first = lines[0];
        var shown = first.Length > MaxShownLength ? first[..MaxShownLength].TrimEnd() : first;
        var moreLines = lines.Count - 1;
        if (moreLines == 0) {
            return shown;
        }

        // TRANSLATORS: {0} is the first line of the text an undo changed, {1} how many lines follow it.
        return _n("{0} and {1} more line", "{0} and {1} more lines", moreLines, shown, moreLines);
    }

    /// <summary>
    /// What <paramref name="text"/>, spaces, tabs and line breaks alone, is: so many line breaks,
    /// spaces or tabs, or blank text when it mixes them.
    /// </summary>
    private static string DescribeWhiteSpace(string text) {
        var lineBreaks = text.Count(character => character == ControlText.LineBreak);
        if (lineBreaks > 0) {
            // TRANSLATORS: Text an undo or a redo changed, when it is nothing but line breaks, as in "Undo: 2 line
            // breaks."
            return _n("{0} line break", "{0} line breaks", lineBreaks, lineBreaks);
        }

        if (text.All(character => character == ' ')) {
            // TRANSLATORS: Text an undo or a redo changed, when it is nothing but spaces, as in "Undo: 3 spaces."
            return _n("{0} space", "{0} spaces", text.Length, text.Length);
        }

        if (text.All(character => character == '\t')) {
            // TRANSLATORS: Tab characters, not the tabs of open files, as in "Undo: 2 tabs."
            return _n("{0} tab", "{0} tabs", text.Length, text.Length);
        }

        // TRANSLATORS: Text an undo or a redo changed, when it mixes spaces, tabs and line breaks, as in "Undo: blank
        // text."
        return _("blank text");
    }
}
