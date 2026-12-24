using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Ui.Dialogs;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using ControlText = Oire.Stilion.Engine.Utils.Constants.ControlText;

namespace Oire.Stilion.Ui;

/// <summary>
/// Find and Replace for a main window: opens its <see cref="FindDialog"/>, seeded with the selection
/// or the word at the caret, and finds, replaces one match or replaces every match in the current
/// tab's text, through a <see cref="TextSearcher"/>, from the dialog or from F3 and Shift+F3 with the
/// dialog open or closed. It always works on the current tab, whichever it is when asked.
/// </summary>
/// <remarks>
/// <para>
/// A match is selected, its line scrolled into view (<see cref="EditorPage.Select"/>), and announced
/// as its text line ("Line 12: " and the line, without its indentation, cut to
/// <see cref="MaxShownLength"/> characters): with the focus in the dialog the screen reader doesn't
/// read the editor, and from the editor it is announced too until the check by ear says whether JAWS
/// and NVDA read the new selection on their own (<see cref="IsMatchAnnouncedFromEditor"/>). Going
/// on from the other end says "Wrapped to the top." or "Wrapped to the bottom." first; no match says
/// "Can't find" and the query.
/// </para>
/// <para>
/// Replace replaces the selection when it's a match, then selects the next match, which it
/// announces, or, with none left, keeps the replaced text selected; a selection that isn't a match
/// is only found from, as Find Next would. Replace All replaces every match in one undoable edit,
/// through TOM (<see cref="EditorPage.ReplaceRange"/>), keeps the selection on the same text, and
/// says how many it replaced. Neither moves the focus. A read-only document refuses both.
/// </para>
/// <para>
/// Every problem and outcome other than a match found also shows after the dialog's Find field and
/// in the status bar's message field (<see cref="ShowMessage"/>). Every member must be called on the
/// GUI thread.
/// </para>
/// </remarks>
internal sealed class FindReplaceController {
    /// <summary>How many characters of a match's line are read at most.</summary>
    internal const int MaxShownLength = 80;

    private readonly Window owner;
    private readonly EditorTabs tabs;
    private readonly IAnnouncer announcer;
    private readonly ILogger logger = Log.ForContext<FindReplaceController>();

    /// <summary>
    /// Finds in <paramref name="tabs"/>' current document, with the dialog owned by
    /// <paramref name="owner"/>, announcing through <paramref name="announcer"/>.
    /// </summary>
    public FindReplaceController(Window owner, EditorTabs tabs, IAnnouncer announcer) {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(announcer);

        this.owner = owner;
        this.tabs = tabs;
        this.announcer = announcer;
        // What the dialog says is about the document before.
        tabs.CurrentChanged += (_, _) => Dialog?.ShowMessage(String.Empty);
    }

    /// <summary>The dialog, once Find or Replace has opened it; hidden, not destroyed, when it closes.</summary>
    internal FindDialog? Dialog { get; private set; }

    /// <summary>
    /// Puts a message in the status bar's message field, empty to clear it; the window sets it, and it
    /// does nothing until then.
    /// </summary>
    internal Action<string> ShowMessage { get; set; } = _ => { };

    /// <summary>
    /// Whether a match found from the editor, the dialog closed or not focused, is announced as one
    /// found from the dialog is; and so whether Next Search Result announces one in the editor that has the focus
    /// already (<see cref="Search.SearchController"/>). On until the check by ear finds JAWS and NVDA read the new
    /// selection on their own (Task 19's manual check).
    /// </summary>
    internal bool IsMatchAnnouncedFromEditor { get; set; } = true;

    /// <summary>What to find: the dialog's Find field, empty before the dialog was opened.</summary>
    internal string Query => Dialog?.Query ?? String.Empty;

    /// <summary>Edit, Find: opens the dialog in Find mode, seeded, with the focus in its Find field.</summary>
    public void ShowFind() => Open(isReplace: false);

    /// <summary>Edit, Replace: opens the dialog in Replace mode, seeded, with the focus in its Find field.</summary>
    public void ShowReplace() => Open(isReplace: true);

    /// <summary>
    /// Find Next and F3: selects the next match after the selection. With nothing to find yet and
    /// the dialog closed, opens it, as Edit, Find does.
    /// </summary>
    public void FindNext() => Find(forward: true);

    /// <summary>
    /// Find Previous and Shift+F3: selects the previous match before the selection. With nothing to
    /// find yet and the dialog closed, opens it, as Edit, Find does.
    /// </summary>
    public void FindPrevious() => Find(forward: false);

    /// <summary>
    /// Replace: replaces the selection when it's a match, then selects the next match; otherwise
    /// finds the next match, as Find Next does.
    /// </summary>
    public void Replace() {
        if (!TryStart(out var page, out var searcher) || !CheckEditable(page)) {
            return;
        }

        var text = page.Text;
        var start = page.Editor.SelectionStart;
        var length = page.Editor.SelectionLength;
        var error = searcher.TryReplace(text, start, length, Dialog?.Replacement ?? String.Empty, out var edit);
        if (error is not null) {
            Report(Describe(error), error);
            return;
        }

        if (edit is null) {
            ShowResult(page, searcher, searcher.FindNext(text, start, length), forward: true, prefix: null);
            return;
        }

        page.ReplaceRange(edit.Start, edit.End, edit.Text);
        var replacedEnd = edit.Start + edit.Text.Length;
        var next = searcher.FindNext(page.Text, edit.Start, edit.Text.Length);
        if (next.Match is null && next.Error is null) {
            // Nothing left to find: the text just put in stays selected, to see what was replaced.
            page.Select(edit.Start, replacedEnd);
            Report(_("Replaced. No more matches."), error: null);
            return;
        }

        // TRANSLATORS: Said before the next match's line, or a problem, once Replace has replaced the selection.
        ShowResult(page, searcher, next, forward: true, prefix: _("Replaced."));
    }

    /// <summary>
    /// Replace All: replaces every match in one undoable edit, keeps the selection on the same text,
    /// and says how many it replaced.
    /// </summary>
    /// <returns>How many matches were replaced.</returns>
    public int ReplaceAll() {
        if (!TryStart(out var page, out var searcher) || !CheckEditable(page)) {
            return 0;
        }

        var text = page.Text;
        var replaced = searcher.ReplaceAll(text, Dialog?.Replacement ?? String.Empty);
        if (replaced.Error is { } error) {
            Report(Describe(error), error);
            return 0;
        }

        if (replaced.Replacement is not { } edit) {
            Report(CantFind(searcher.Query), error: null);
            return 0;
        }

        // Replacing every match with itself changes nothing, and leaves nothing to undo.
        if (!text.AsSpan(edit.Start, edit.Length).SequenceEqual(edit.Text)) {
            var start = page.Editor.SelectionStart;
            var end = start + page.Editor.SelectionLength;
            page.ReplaceRange(edit.Start, edit.End, edit.Text);
            var newStart = replaced.MapPosition(start);
            var newEnd = Math.Max(newStart, replaced.MapPosition(end));
            if (page.Editor.SelectionStart != newStart || page.Editor.SelectionStart + page.Editor.SelectionLength != newEnd) {
                page.Editor.Select(newStart..newEnd);
            }
        }

        // TRANSLATORS: {0} is how many matches Replace All replaced.
        Report(_n("Replaced {0} match.", "Replaced {0} matches.", replaced.Count, replaced.Count), error: null);
        return replaced.Count;
    }

    /// <summary>
    /// The sentence that says why a search couldn't run: an empty query, a pattern that doesn't parse
    /// (where, and what's wrong with it), or a search that took too long.
    /// </summary>
    internal static string Describe(TextSearchError error) {
        ArgumentNullException.ThrowIfNull(error);

        return error.Kind switch {
            // TRANSLATORS: Said, and shown in the dialog, when the Find field is empty.
            TextSearchErrorKind.EmptyQuery => _("Type what to find."),
            TextSearchErrorKind.TimedOut => _("The search took too long and was stopped."),
            _ when error.Position >= 0 =>
                // TRANSLATORS: {0} is where in the regular expression the problem is, counted from 1; {1} is a sentence
                // that says what the problem is, such as "An opening parenthesis is never closed."
                _("The regular expression has a problem at character {0}. {1}", error.Position + 1, DescribeParseError(error.ParseError)),
            // TRANSLATORS: {0} is a sentence that says what the problem is, such as "It refers to a group that isn't
            // there."
            _ => _("The regular expression has a problem. {0}", DescribeParseError(error.ParseError)),
        };
    }

    /// <summary>"Line 12: " and the line, without its indentation, cut to <see cref="MaxShownLength"/> characters.</summary>
    /// <param name="line">The line, counted from 0.</param>
    /// <param name="lineText">The line's text, without its line break.</param>
    internal static string DescribeLine(int line, string lineText) {
        ArgumentNullException.ThrowIfNull(lineText);

        var shown = lineText.Trim();
        if (shown.Length == 0) {
            // TRANSLATORS: {0} is the number of a line with nothing on it but spaces or tabs.
            return _("Line {0}, blank.", line + 1);
        }

        if (shown.Length > MaxShownLength) {
            // Never half a surrogate pair.
            var cut = Char.IsHighSurrogate(shown[MaxShownLength - 1]) ? MaxShownLength - 1 : MaxShownLength;
            shown = shown[..cut].TrimEnd();
        }

        // TRANSLATORS: {0} is the number of the line a match was found on, {1} the line's text.
        return _("Line {0}: {1}", line + 1, shown);
    }

    /// <summary>
    /// What a pattern's problem is, in a sentence, the characters named in words: screen readers leave most
    /// punctuation out.
    /// </summary>
    private static string DescribeParseError(RegexParseError error) => error switch {
        RegexParseError.InsufficientClosingParentheses => _("An opening parenthesis is never closed."),
        RegexParseError.InsufficientOpeningParentheses => _("A closing parenthesis was never opened."),
        RegexParseError.UnterminatedBracket => _("An opening square bracket is never closed."),
        // TRANSLATORS: In a regular expression, a repeat sign says how many times what is before it may come.
        RegexParseError.QuantifierAfterNothing => _("A repeat sign, such as * or +, has nothing before it to repeat."),
        RegexParseError.NestedQuantifiersNotParenthesized => _("Two repeat signs follow each other. Put the part with the first one in parentheses."),
        // TRANSLATORS: Said after "The regular expression has a problem."; "it" is the regular expression.
        RegexParseError.UnescapedEndingBackslash => _("It ends with a backslash that has nothing after it to escape."),
        RegexParseError.UndefinedNumberedReference or RegexParseError.UndefinedNamedReference
            // TRANSLATORS: Said after "The regular expression has a problem."; "it" is the regular expression.
            or RegexParseError.AlternationHasUndefinedReference => _("It refers to a group that isn't there."),
        RegexParseError.ReversedCharacterRange => _("A range in square brackets goes backwards, such as z-a."),
        RegexParseError.ReversedQuantifierRange => _("A repeat count in braces goes backwards, such as {3,1}."),
        RegexParseError.UnrecognizedEscape => _("A backslash comes before a character it can't escape."),
        // TRANSLATORS: The question mark after the opening parenthesis of a group in a regular expression.
        RegexParseError.InvalidGroupingConstruct => _("A group that starts with a question mark isn't of a kind .NET knows."),
        RegexParseError.UnrecognizedUnicodeProperty or RegexParseError.InvalidUnicodePropertyEscape
            or RegexParseError.MalformedUnicodePropertyEscape => _("A Unicode category, such as the L in \\p{L}, isn't one .NET knows."),
        // TRANSLATORS: Said after "The regular expression has a problem."; "it" is the regular expression.
        _ => _("It can't be read."),
    };

    /// <summary>"Can't find" and the query.</summary>
    private static string CantFind(string query) =>
        // TRANSLATORS: {0} is what the user searched for.
        _("Can't find {0}.", query);

    /// <summary>Opens the dialog, creating it the first time, in the mode asked for, seeded from the current tab.</summary>
    private void Open(bool isReplace) {
        if (Dialog is null) {
            Dialog = new FindDialog(owner);
            Dialog.FindNextRequested += (_, _) => FindNext();
            Dialog.FindPreviousRequested += (_, _) => FindPrevious();
            Dialog.ReplaceRequested += (_, _) => Replace();
            Dialog.ReplaceAllRequested += (_, _) => ReplaceAll();
            Dialog.Closed += (_, _) => tabs.FocusCurrent();
        }

        var dialog = Dialog;
        dialog.SetMode(isReplace);
        dialog.ShowMessage(String.Empty);
        if (tabs.Current is { } page && FindSeed(page) is { } seed) {
            dialog.FindField.ChangeValue(dialog.RegularExpressionBox.IsChecked ? Regex.Escape(seed) : seed);
        }

        dialog.Show();
        dialog.Raise();
        dialog.FindField.SetFocus();
        // Typing replaces it.
        dialog.FindField.SelectAll();
    }

    /// <summary>
    /// What the dialog is seeded with: the selection, when it's on one line, or the word at the
    /// caret; null for neither, which leaves what the Find field holds.
    /// </summary>
    internal static string? FindSeed(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var lines = page.Lines;
        var start = Math.Clamp(page.Editor.SelectionStart, 0, lines.Length);
        if (Math.Min(page.Editor.SelectionLength, lines.Length - start) > 0) {
            return SelectionOnOneLine(page);
        }

        var line = lines.GetLine(start);
        var lineStart = lines.GetLineStart(line);
        var lineText = page.GetText(lineStart, lines.GetLineLength(line));
        var at = start - lineStart;
        var wordStart = at;
        while (wordStart > 0 && TextSearcher.IsWordCharacter(lineText[wordStart - 1])) {
            wordStart--;
        }

        var wordEnd = at;
        while (wordEnd < lineText.Length && TextSearcher.IsWordCharacter(lineText[wordEnd])) {
            wordEnd++;
        }

        return wordEnd > wordStart ? lineText[wordStart..wordEnd] : null;
    }

    /// <summary>The text selected in <paramref name="page"/> when it's on one line; null for none, or for more.</summary>
    internal static string? SelectionOnOneLine(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var start = Math.Clamp(page.Editor.SelectionStart, 0, page.Lines.Length);
        var length = Math.Clamp(page.Editor.SelectionLength, 0, page.Lines.Length - start);
        if (length == 0) {
            return null;
        }

        var selected = page.GetText(start, length);
        return selected.Contains(ControlText.LineBreak, StringComparison.Ordinal) ? null : selected;
    }

    /// <summary>Finds the next or previous match and selects it, or says why not.</summary>
    private void Find(bool forward) {
        if (Query.Length == 0 && Dialog?.IsShown != true) {
            // Nothing to find yet: ask what, as Notepad does.
            ShowFind();
            return;
        }

        if (!TryStart(out var page, out var searcher)) {
            return;
        }

        var text = page.Text;
        var start = page.Editor.SelectionStart;
        var length = page.Editor.SelectionLength;
        var result = forward ? searcher.FindNext(text, start, length) : searcher.FindPrevious(text, start, length);
        ShowResult(page, searcher, result, forward, prefix: null);
    }

    /// <summary>
    /// Selects <paramref name="result"/>'s match and announces its line, after
    /// <paramref name="prefix"/> and whether the search wrapped, or says there's none, or why it failed.
    /// </summary>
    private void ShowResult(EditorPage page, TextSearcher searcher, TextSearchResult result, bool forward, string? prefix) {
        if (result.Error is { } error) {
            Report(Join(prefix, Describe(error)), error);
            return;
        }

        if (result.Match is not { } match) {
            Report(Join(prefix, CantFind(searcher.Query)), error: null);
            return;
        }

        page.Select(match.Start, match.End);
        var wrapped = !result.IsWrapped ? null
            : forward
                // TRANSLATORS: The search passed the end of the file and went on from its start.
                ? _("Wrapped to the top.")
                // TRANSLATORS: A search backwards passed the start of the file and went on from its end.
                : _("Wrapped to the bottom.");
        var shown = Join(prefix, wrapped);
        ShowMessage(shown ?? String.Empty);
        Dialog?.ShowMessage(shown ?? String.Empty);
        if (IsMatchAnnouncedFromEditor || IsFocusInDialog()) {
            AnnounceMatch(page, match.Start, shown);
        }
    }

    /// <summary>
    /// Announces the line of the match at <paramref name="start"/> in <paramref name="page"/>, after
    /// <paramref name="prefix"/>, such as that the search wrapped, in one announcement, so neither cuts the other off.
    /// Next Search Result does it too, so both say a match in the same words.
    /// </summary>
    internal void AnnounceMatch(EditorPage page, int start, string? prefix) {
        ArgumentNullException.ThrowIfNull(page);

        var lines = page.Lines;
        var line = lines.GetLine(start);
        var lineText = page.GetText(lines.GetLineStart(line), lines.GetLineLength(line));
        announcer.Announce(Join(prefix, DescribeLine(line, lineText)), AnnouncementPriority.Medium);
    }

    /// <summary>Whether the focus is in the dialog, shown, where the screen reader doesn't read the editor.</summary>
    private bool IsFocusInDialog() =>
        Dialog is { IsShown: true } dialog
        && Window.FindFocus() is { } focus
        && (ReferenceEquals(focus, dialog) || dialog.IsDescendant(focus));

    /// <summary>
    /// The current tab and a searcher for the dialog's query and options; false, having said why, with
    /// no document open or a query that can't be searched for.
    /// </summary>
    private bool TryStart(out EditorPage page, out TextSearcher searcher) {
        page = null!;
        searcher = null!;
        if (tabs.Current is not { } current) {
            Report(_("No file is open."), error: null);
            return false;
        }

        TextSearcher made = new(Query, Dialog?.Options ?? new TextSearchOptions());
        if (made.Error is { } error) {
            Report(Describe(error), error);
            return false;
        }

        page = current;
        searcher = made;
        return true;
    }

    /// <summary>Whether <paramref name="page"/>'s text can be replaced; when it can't, says so.</summary>
    private bool CheckEditable(EditorPage page) {
        if (page.Editor.IsEditable) {
            return true;
        }

        Report(_("The file is read-only, so nothing was replaced."), error: null);
        return false;
    }

    /// <summary>
    /// Announces <paramref name="message"/> and shows it after the dialog's Find field and in the
    /// status bar; logs what kind of error <paramref name="error"/> is when there's one.
    /// </summary>
    private void Report(string message, TextSearchError? error) {
        if (error is { Kind: not TextSearchErrorKind.EmptyQuery }) {
            // Not the query, nor .NET's message, which quotes it: what the user searches for stays out of the log.
            logger.Information(
                "A search failed: {Kind}, {ParseError} at {Position}",
                error.Kind,
                error.ParseError,
                error.Position
            );
        }

        ShowMessage(message);
        Dialog?.ShowMessage(message);
        announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>Two sentences with a space between, either of them null for none; null when both are.</summary>
    [return: NotNullIfNotNull(nameof(second))]
    private static string? Join(string? first, string? second) =>
        first is null ? second
            : second is null ? first
            // TRANSLATORS: Two sentences said one after the other, such as "Replaced." and "Line 12: x = 1".
            : _p("two sentences", "{0} {1}", first, second);
}
