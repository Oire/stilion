using System.Globalization;
using Oire.Stilion.Engine.Text;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Go, Go to Line: asks for a line of the file, or a line and a column written <c>line:column</c>,
/// such as <c>12:5</c>, with the current line filled in and selected, and OK and Cancel. OK, or
/// Enter, moves there and closes; a number out of range, or anything that isn't a number, keeps the
/// dialog open and says why beside the field and through the screen reader. Escape cancels.
/// </summary>
/// <remarks>
/// <para>
/// Lines are the file's, as <see cref="LineMap"/> counts them, never the editor's display lines: with
/// word wrap on, or a soft line break in the text, line 12 is still the file's twelfth line. Columns
/// are counted as the status bar counts them, from 1, a tab one character.
/// </para>
/// <para>
/// It moves the caret before it closes, so the editor, which gets the focus back as the dialog
/// goes, is read by the screen reader at its new line.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class GoToLineDialog: Dialog {
    /// <summary>The field's smallest width, in device-independent pixels.</summary>
    private const int FieldWidth = 240;

    /// <summary>
    /// The width the problem beside the field wraps at, in device-independent pixels, so a long one
    /// takes more lines rather than a wider dialog.
    /// </summary>
    private const int ProblemWidth = 320;

    private readonly LineMap lines;
    private readonly IAnnouncer announcer;
    private readonly Action<int> goTo;

    /// <summary>
    /// Creates the dialog over <paramref name="parent"/>, for a text whose lines are
    /// <paramref name="lines"/>, with <paramref name="currentLine"/> filled in and selected.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="lines">The lines of the text, as the file counts them.</param>
    /// <param name="currentLine">The caret's line, counted from 1, filled in at first.</param>
    /// <param name="announcer">What says why a line can't be gone to.</param>
    /// <param name="goTo">
    /// Moves the caret to a position in the text: called with the position asked for, before the
    /// dialog closes.
    /// </param>
    public GoToLineDialog(Window parent, LineMap lines, int currentLine, IAnnouncer announcer, Action<int> goTo)
        : base(parent, _("Go to Line")) {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(announcer);
        ArgumentNullException.ThrowIfNull(goTo);

        this.lines = lines;
        this.announcer = announcer;
        this.goTo = goTo;

        // The label first: a control takes its accessible name from the StaticText just before it.
        // TRANSLATORS: {0} is how many lines the file has.
        FieldLabel = new StaticText(this, _("&Line number, 1 to {0}:", lines.LineCount));
        // "12:5" in every language: the line comes first.
        Field = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        ClipboardHandler.AttachToField(Field);
        Field.MinSize = new Size(FromDip(FieldWidth), -1);
        Field.ChangeValue(currentLine.ToString(CultureInfo.CurrentCulture));
        // After the field, so it names nothing; empty until a line can't be gone to.
        Problem = new StaticText(this, String.Empty);
        Field.TextChanged += (_, _) => ShowProblem(String.Empty);

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(FieldLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Field, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Problem, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        var buttons = CreateStdDialogButtonSizer(DialogButtons.Ok | DialogButtons.Cancel);
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.All, border));
        Sizer = sizer;
        // Before wxWidgets' own handler, which would close the dialog whatever the field holds.
        OkButton = buttons.AffirmativeButton ?? throw new InvalidOperationException("The dialog has no OK button.");
        OkButton.Click += (_, e) => {
            if (TryGoTo()) {
                // wxWidgets closes the dialog, modal or not.
                e.Skip();
            }
        };
        Fit();
        CenterOnParent();
        Field.SetFocus();
        // Typing replaces it.
        Field.SelectAll();
    }

    /// <summary>The label before the field, which names it.</summary>
    internal StaticText FieldLabel { get; }

    /// <summary>The field the line, or <c>line:column</c>, is typed in.</summary>
    internal TextCtrl Field { get; }

    /// <summary>What's wrong with the field's text, beside it; empty while nothing is.</summary>
    internal StaticText Problem { get; }

    /// <summary>The OK button, the dialog's default, which Enter presses.</summary>
    internal Button OkButton { get; }

    /// <summary>
    /// Asks for a line of <paramref name="page"/>'s text over <paramref name="parent"/>, and moves
    /// the page's caret there (<see cref="EditorPage.GoToPosition"/>) before the dialog closes. A page that has gone
    /// meanwhile, as when a file still being read came in its place, has no caret to move: the dialog just closes.
    /// </summary>
    /// <param name="parent">The window the dialog is over.</param>
    /// <param name="page">The page whose caret moves.</param>
    /// <param name="announcer">Says what's wrong with what was typed.</param>
    /// <param name="going">Run just before the caret moves; null for nothing.</param>
    /// <returns>Whether the caret moved; false when the user canceled.</returns>
    public static bool Ask(Window parent, EditorPage page, IAnnouncer announcer, Action? going = null) {
        ArgumentNullException.ThrowIfNull(page);

        var lines = page.Lines;
        var currentLine = lines.GetLine(Math.Clamp(page.Editor.InsertionPoint, 0, lines.Length)) + 1;
        using GoToLineDialog dialog = new(parent, lines, currentLine, announcer, position => {
            if (!page.IsDisposed) {
                going?.Invoke();
                page.GoToPosition(position);
            }
        });
        return dialog.ShowModal() == StandardId.Ok && !page.IsDisposed;
    }

    /// <summary>
    /// Goes to what the field asks for and says true, or, when that's no place in the text, shows
    /// why beside the field, announces it, and says false. The focus and the field's text stay as
    /// they are either way. What OK and Enter do, before the dialog closes.
    /// </summary>
    internal bool TryGoTo() {
        var problem = FindPosition(Field.Value, lines, out var position);
        if (problem is not null) {
            ShowProblem(problem);
            announcer.Announce(problem, AnnouncementPriority.Medium);
            return false;
        }

        goTo(position);
        return true;
    }

    /// <summary>
    /// Finds the position in the text that <paramref name="text"/> asks for: a line, the start of
    /// it, or <c>line:column</c>, both counted from 1, spaces around either number allowed.
    /// </summary>
    /// <param name="text">What the user typed.</param>
    /// <param name="lines">The lines of the text, as the file counts them.</param>
    /// <param name="position">The position asked for, or 0 when it's no place in the text.</param>
    /// <returns>
    /// Null when the text asks for a place in the text; otherwise a short sentence saying why it
    /// doesn't, to show and announce.
    /// </returns>
    internal static string? FindPosition(string text, LineMap lines, out int position) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lines);

        position = 0;
        if (String.IsNullOrWhiteSpace(text)) {
            return _("Type a line number.");
        }

        var parts = text.Split(':');
        if (parts.Length > 2 || !parts.All(part => IsNumber(part.Trim()))) {
            // TRANSLATORS: 12:5 is typed so in every language.
            return _("Type a line number, such as 12, or a line and a column, such as 12:5.");
        }

        var lineText = parts[0].Trim();
        // Digits that don't fit an int are a number past every line.
        if (!Int32.TryParse(lineText, NumberStyles.None, CultureInfo.InvariantCulture, out var line)
            || line < 1 || line > lines.LineCount) {
            // TRANSLATORS: {0} is the line typed, {1} how many lines the file has.
            return _("There's no line {0}. Type a number from 1 to {1}.", lineText, lines.LineCount);
        }

        var start = lines.GetLineStart(line - 1);
        if (parts.Length == 1) {
            position = start;
            return null;
        }

        var columnText = parts[1].Trim();
        var lastColumn = lines.GetLineLength(line - 1) + 1;
        if (!Int32.TryParse(columnText, NumberStyles.None, CultureInfo.InvariantCulture, out var column)
            || column < 1 || column > lastColumn) {
            // TRANSLATORS: {0} is the line, {1} its last column: one past its last character.
            return _("Line {0} has columns 1 to {1}.", line, lastColumn);
        }

        position = start + column - 1;
        return null;
    }

    /// <summary>Whether <paramref name="text"/> is digits alone, 0 to 9, at least one.</summary>
    private static bool IsNumber(string text) => text.Length > 0 && text.All(Char.IsAsciiDigit);

    /// <summary>Shows <paramref name="problem"/> beside the field, wrapped, unless it shows already; empty clears it.</summary>
    private void ShowProblem(string problem) {
        if (String.Equals(Problem.Label, problem, StringComparison.Ordinal)) {
            return;
        }

        Problem.Label = problem;
        Problem.Wrap(FromDip(ProblemWidth));
        Fit();
    }
}
