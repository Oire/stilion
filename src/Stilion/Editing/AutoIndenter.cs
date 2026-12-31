using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Ui;
using static Oire.Stilion.Utils.Translation;
using ControlText = Oire.Stilion.Engine.Utils.Constants.ControlText;

namespace Oire.Stilion.Editing;

/// <summary>
/// What Enter, Tab and Shift+Tab do in an editor: Enter keeps the line's indentation, Tab indents and
/// Shift+Tab outdents, each as one undoable edit, with the indentation the document's
/// <c>.editorconfig</c> gives (<see cref="EditorPage.Indentation"/>).
/// </summary>
/// <remarks>
/// <para>
/// Enter inserts a line break and the whitespace that starts the line, up to the insertion point,
/// over the selection if there is one. Tab with nothing selected, or a selection within one line,
/// inserts one indentation level over it: a tab, or spaces up to the next level's column, a tab
/// counting as <see cref="Indentation.TabWidth"/> columns. Shift+Tab with nothing selected takes away
/// the whitespace before the insertion point back to the previous level: a tab, or the spaces back
/// to it. A selection over several lines, or Shift+Tab with a selection within one, indents or
/// outdents each line it touches, a line it ends at the start of left out, and empty lines left
/// alone by Tab; the selection then covers the same text.
/// </para>
/// <para>
/// Text is put in at the insertion point as typing puts it (<see cref="WxKit.TextCtrl.WriteText"/>),
/// and lines are changed through TOM (<see cref="EditorPage.ReplaceRange"/>), which doesn't move the
/// selection, and which screen readers don't echo: what Tab and Shift+Tab changed that way is said
/// (<see cref="Announce"/>), how many lines, or that there was nothing to outdent. A Tab typed at the
/// insertion point, which they do echo, says nothing. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
/// <param name="page">The editor page whose keys these are.</param>
internal sealed class AutoIndenter(EditorPage page) {
    private readonly EditorPage page = page ?? throw new ArgumentNullException(nameof(page));

    /// <summary>
    /// Says what Tab and Shift+Tab changed through TOM, which screen readers don't echo: the window's
    /// announcer; nothing is said while it's null.
    /// </summary>
    internal Action<string>? Announce { get; set; }

    /// <summary>
    /// Enter: a line break, and the current line's indentation up to the insertion point, or none while the page can't tell
    /// where the line starts (<see cref="EditorPage.IsBehind"/>).
    /// </summary>
    public void BreakLine() {
        if (!page.TryCatchUp()) {
            page.Editor.WriteText(ControlText.LineBreakText);
            return;
        }

        var start = page.Editor.SelectionStart;
        var lineStart = LineStartOf(start);
        var before = page.GetText(lineStart, start - lineStart);
        page.Editor.WriteText(ControlText.LineBreakText + before[..LeadingWhitespaceLength(before)]);
    }

    /// <summary>Tab: one indentation level at the insertion point, or before each line of a selection over several.</summary>
    public void Indent() {
        // The lines of an older text would put it in the wrong places.
        if (!page.TryCatchUp()) {
            return;
        }

        var (start, end) = Selection;
        if (!SpansLines(start, end)) {
            var lineStart = LineStartOf(start);
            var indentation = page.Indentation;
            var unit = indentation.Style == IndentStyle.Tab
                ? "\t"
                : new string(' ', indentation.Size - (ColumnOf(lineStart, start) % indentation.Size));
            page.Editor.WriteText(unit);
            return;
        }

        var level = page.Indentation.Unit;
        var count = ChangeLines(
            start,
            end,
            line => line.Length == 0 ? 0 : level.Length,
            (line, _) => line.Length == 0 ? line : level + line
        );
        Announce?.Invoke(count > 0
            // TRANSLATORS: Said after Tab moved lines one level to the right; {0} is how many lines.
            ? _n("Indented {0} line.", "Indented {0} lines.", count, count)
            : _("Nothing to indent."));
    }

    /// <summary>
    /// Shift+Tab: takes away the whitespace before the insertion point back to the previous level,
    /// or one level from each line of a selection.
    /// </summary>
    public void Outdent() {
        if (!page.TryCatchUp()) {
            return;
        }

        var (start, end) = Selection;
        if (start == end) {
            var lineStart = LineStartOf(start);
            var before = page.GetText(lineStart, start - lineStart);
            var removed = WhitespaceBackToLevel(before);
            if (removed > 0) {
                page.ReplaceRange(start - removed, start, String.Empty);
            }

            Announce?.Invoke(removed > 0
                // TRANSLATORS: Said after Shift+Tab took away one level of indentation before the insertion point.
                ? _("Outdented.")
                : _("Nothing to outdent."));
            return;
        }

        var count = ChangeLines(start, end, line => -LevelLength(line), (line, length) => line[length..]);
        Announce?.Invoke(count > 0
            // TRANSLATORS: Said after Shift+Tab moved lines one level to the left; {0} is how many lines.
            ? _n("Outdented {0} line.", "Outdented {0} lines.", count, count)
            : _("Nothing to outdent."));
    }

    /// <summary>The selection, start before end.</summary>
    private (int Start, int End) Selection {
        get {
            var start = page.Editor.SelectionStart;
            return (start, start + page.Editor.SelectionLength);
        }
    }

    /// <summary>Whether a selection from <paramref name="start"/> to <paramref name="end"/> holds a line break.</summary>
    private bool SpansLines(int start, int end) => page.Lines.GetLine(start) != page.Lines.GetLine(end);

    /// <summary>Where the line <paramref name="position"/> is on starts.</summary>
    private int LineStartOf(int position) => page.Lines.GetLineStart(page.Lines.GetLine(position));

    /// <summary>
    /// The column of <paramref name="position"/> on the line starting at <paramref name="lineStart"/>,
    /// counted from 0, each tab taking the columns to the next tab stop.
    /// </summary>
    private int ColumnOf(int lineStart, int position) {
        var tabWidth = page.Indentation.TabWidth;
        var column = 0;
        foreach (var character in page.GetText(lineStart, position - lineStart)) {
            column = character == '\t' ? ((column / tabWidth) + 1) * tabWidth : column + 1;
        }

        return column;
    }

    /// <summary>
    /// How many characters at the end of <paramref name="before"/>, the line up to the insertion
    /// point, Shift+Tab takes away: a tab, or the spaces back to the previous level's column.
    /// </summary>
    private int WhitespaceBackToLevel(string before) {
        if (before.Length == 0) {
            return 0;
        }

        if (before[^1] == '\t') {
            return 1;
        }

        var size = page.Indentation.Size;
        var column = 0;
        var tabWidth = page.Indentation.TabWidth;
        foreach (var character in before) {
            column = character == '\t' ? ((column / tabWidth) + 1) * tabWidth : column + 1;
        }

        var wanted = column % size == 0 ? size : column % size;
        var spaces = 0;
        while (spaces < wanted && spaces < before.Length && before[before.Length - 1 - spaces] == ' ') {
            spaces++;
        }

        return spaces;
    }

    /// <summary>
    /// How many characters one level takes away from the start of <paramref name="line"/>: a tab, or
    /// up to a level of spaces.
    /// </summary>
    private int LevelLength(string line) {
        if (line.StartsWith('\t')) {
            return 1;
        }

        var spaces = 0;
        while (spaces < page.Indentation.Size && spaces < line.Length && line[spaces] == ' ') {
            spaces++;
        }

        return spaces;
    }

    /// <summary>
    /// Changes each line the selection from <paramref name="start"/> to <paramref name="end"/>
    /// touches, as one edit, and selects the same text again.
    /// </summary>
    /// <returns>How many lines changed.</returns>
    /// <param name="start">The selection's start.</param>
    /// <param name="end">The selection's end.</param>
    /// <param name="change">How many characters each line gains at its start (negative: loses), from the line's text.</param>
    /// <param name="apply">The line changed, from its text and what <paramref name="change"/> said, negated for a loss.</param>
    private int ChangeLines(int start, int end, Func<string, int> change, Func<string, int, string> apply) {
        var lines = page.Lines;
        var firstLine = lines.GetLine(start);
        var lastLine = lines.GetLine(end);
        // A selection that ends at a line's start, as selecting whole lines does, leaves that line out.
        if (lastLine > firstLine && end == lines.GetLineStart(lastLine)) {
            lastLine--;
        }

        var blockStart = lines.GetLineStart(firstLine);
        var blockEnd = lines.GetLineStart(lastLine) + lines.GetLineLength(lastLine);
        List<string> changed = [];
        var count = 0;
        var newStart = start;
        var newEnd = end;
        for (var line = firstLine; line <= lastLine; line++) {
            var lineStart = lines.GetLineStart(line);
            var text = page.GetText(lineStart, lines.GetLineLength(line));
            var delta = change(text);
            var after = apply(text, Math.Abs(delta));
            changed.Add(after);
            if (!String.Equals(after, text, StringComparison.Ordinal)) {
                count++;
            }

            // Text gained or lost at a line's start moves each end of the selection after it; one
            // inside lost text goes to where the line's text now starts.
            newStart += Moved(start, lineStart, delta);
            newEnd += Moved(end, lineStart, delta);
        }

        var replacement = String.Join(ControlText.LineBreak, changed);
        if (String.Equals(replacement, page.GetText(blockStart, blockEnd - blockStart), StringComparison.Ordinal)) {
            return 0;
        }

        page.ReplaceRange(blockStart, blockEnd, replacement);
        page.Editor.Select(newStart..newEnd);
        return count;
    }

    /// <summary>
    /// How far <paramref name="position"/> moves when a line starting at <paramref name="lineStart"/>
    /// gains (or loses, negative) <paramref name="delta"/> characters at its start.
    /// </summary>
    private static int Moved(int position, int lineStart, int delta) {
        if (delta >= 0) {
            // Text put in at a line's start goes before an end there, except the selection's start
            // at the very start of its line, which keeps the new indentation in the selection.
            return position > lineStart ? delta : 0;
        }

        return position <= lineStart ? 0 : -Math.Min(-delta, position - lineStart);
    }

    /// <summary>How many spaces and tabs <paramref name="text"/> starts with.</summary>
    private static int LeadingWhitespaceLength(string text) {
        var length = 0;
        while (length < text.Length && text[length] is ' ' or '\t') {
            length++;
        }

        return length;
    }
}
