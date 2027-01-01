using System.Globalization;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Panes;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Search;

/// <summary>
/// Searches the files of a main window's open folder for what its <see cref="SearchPane"/> asks, through the
/// folder's <see cref="IWorkspace"/>, and has the page show the results as they come. How it ended, or why it didn't
/// run, is said once and shown on the page. With the setting on, a search also starts by itself once the user stops typing
/// for a moment (<see cref="SearchTypedAsync"/>). It also opens the matches: the one asked for in
/// the tree, and the next or previous one from anywhere in the window (<see cref="GoAsync"/>); and copies the one selected
/// in the tree (<see cref="CopyAsync"/>).
/// </summary>
/// <remarks>
/// The search runs in the background. Each batch goes to the GUI thread, and the next is asked for only once it's shown,
/// so the window takes keys between them however fast ripgrep is. Another search, another folder, hiding the panel
/// and closing the window stop the one under way (<see cref="Stop"/>), and what it still had to show is dropped. Every
/// member must be called on the GUI thread.
/// </remarks>
internal sealed class SearchController: IDisposable {
    /// <summary>The fewest characters to search for that a search starts by itself with.</summary>
    internal const int MinimumTyped = 2;

    /// <summary>How long after the last change of the page's fields a search starts by itself.</summary>
    internal static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(500);

    private readonly MainWindow window;
    private readonly SearchPane pane;
    private readonly ILogger logger = Log.ForContext<SearchController>();

    /// <summary>Waits for the user to stop typing.</summary>
    private IDelayTimer typing = new DelayTimer();

    /// <summary>The search under way; null while there is none.</summary>
    private SearchAttempt? running;

    /// <summary>
    /// The search that got to its end, whose results the page has; null when the last one started is under way,
    /// was stopped or failed, before the first one, and in another folder.
    /// </summary>
    private SearchAttempt? last;

    /// <summary>
    /// Why the last search couldn't look into the files, which the user knows, so searches that start by themselves don't
    /// tell it at each pause; null once one could.
    /// </summary>
    private string? failure;

    /// <summary>The folder the results are of; null before the first search.</summary>
    private IWorkspace? searched;

    /// <summary>The match opened last, or being opened, which the next one comes after; null for none of the results.</summary>
    private SearchResultNode? current;

    /// <summary>
    /// What the tree had selected when <see cref="current"/> was opened, or since then by the controller: another item
    /// there is the user's own choice.
    /// </summary>
    private SearchResultNode? settled;

    /// <summary>How many matches were asked for, so a file that took its time knows that the user went on.</summary>
    private int openings;

    /// <summary>
    /// <see cref="openings"/> as the user last changed a field of the page: a match asked for since then is the newer wish.
    /// </summary>
    private int openingsAsTyped;

    /// <summary>Whether what is shown beside the field is a mistake the last search found in what was typed.</summary>
    private bool isMistakeShown;

    /// <summary>How many times a result was copied, so a line that took its time doesn't replace the one copied after it.</summary>
    private int copies;

    /// <summary>Searches <paramref name="window"/>'s folder whenever <paramref name="pane"/>, its search page, asks.</summary>
    public SearchController(MainWindow window, SearchPane pane) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pane);

        this.window = window;
        this.pane = pane;
        Progress = new SearchProgress(window, pane) { CanSay = () => running is { } attempt && CanSay(attempt) };
        FindWorkspace = () => window.Workspace;
        typing.Elapsed += OnTypingPaused;
        pane.FieldsChanged += (_, _) => {
            openingsAsTyped = openings;
            if (SearchesAsTyped) {
                typing.Start(TypingPause);
            }
        };
        pane.SearchRequested += async (_, _) => await SearchAsync();
        pane.StopRequested += (_, _) => {
            if (Leave() is { Length: > 0 } message) {
                window.Announcer.Announce(message, AnnouncementPriority.Medium);
            }
        };
        pane.Results.OpenRequested += async (_, match) => await OpenAsync(match);
    }

    /// <summary>The folder to search, the window's, null when none is open; tests replace it, to give the results.</summary>
    internal Func<IWorkspace?> FindWorkspace { get; set; }

    /// <summary>What the user is told of a search stopped before its end.</summary>
    private static string StoppedText =>
        // TRANSLATORS: Shown on the search page, and said, when the user stopped the search or hid the page before the search
        // had ended. It's said after "The panel is hidden." then.
        _("The search was stopped.");

    private static string ClearedText =>
        // TRANSLATORS: Said once the user has emptied the field for what to search for: the search page's results, and what it
        // said of them, are gone, as if nothing had been searched for. Search is a noun. It's said after "The panel is hidden."
        // or "The search was stopped." when they did that just after.
        _("Search cleared.");

    /// <summary>
    /// What waits <see cref="TypingPause"/> after the last change of the page's fields: WxKit's timer, or one tests fire
    /// themselves. Setting it disposes the one before.
    /// </summary>
    internal IDelayTimer TypingTimer {
        get => typing;
        set {
            ArgumentNullException.ThrowIfNull(value);

            typing.Elapsed -= OnTypingPaused;
            typing.Dispose();
            typing = value;
            typing.Elapsed += OnTypingPaused;
        }
    }

    /// <summary>How the search under way goes, on the page and for the ear.</summary>
    internal SearchProgress Progress { get; }

    /// <summary>Whether a search is under way.</summary>
    internal bool IsRunning => running is not null;

    /// <summary>
    /// The user asks for a search: searches for what the page's fields say, in place of the search under way, and completes
    /// once this one has ended or was stopped. One under way for the same is the one they get. With no folder open, it says so.
    /// With nothing to search for, it says that, and the page is cleared, as it is once the field is left empty.
    /// </summary>
    internal async Task SearchAsync() {
        typing.Stop();
        if (FindWorkspace() is not { } workspace) {
            Refuse(NoFolderText, canSay: true);
            return;
        }

        var state = pane.State;
        if (state.Text.Length == 0) {
            // No typing pause comes now that would do it, or none at all with the setting off. The message says enough.
            Clear();
            // TRANSLATORS: Said, and shown on the search page, when the field for what to search for is empty.
            Refuse(_("Type what to search for."), canSay: true);
            return;
        }

        if (running is { } attempt && attempt.IsFor(workspace, state)) {
            attempt.IsAsked = true;
            await attempt.Ended.Task;
            return;
        }

        await RunAsync(workspace, state, isAsked: true);
    }

    /// <summary>
    /// The user stopped typing for a moment: searches as <see cref="SearchAsync"/> does, unless there's too little to search
    /// for, or the same search is under way or has given the page its results. One that was stopped or failed gave it
    /// none, or not all, so the same starts again. With the field empty, the page is as before the first search, and the user
    /// is told if anything went. With a single character, the search under way, for a text that is gone, stops, whoever
    /// asked for it. That, and what is missing or wrong, is shown and not said, since they may not have finished.
    /// </summary>
    internal async Task SearchTypedAsync() {
        typing.Stop();
        var state = pane.State;
        if (!SearchesAsTyped || !window.IsOpen) {
            return;
        }

        var workspace = FindWorkspace();
        // First, since Enter searches for a single character too.
        if (workspace is not null && (running ?? last) is { } attempt && attempt.IsFor(workspace, state)) {
            // They typed something and took it back, and the end came meanwhile.
            if (attempt.Unsaid is { } message) {
                attempt.Unsaid = null;
                window.Announcer.Announce(message, AnnouncementPriority.Medium);
            }

            return;
        }

        if (state.Text.Length == 0) {
            if (ClearEmptied()) {
                window.Announcer.Announce(ClearedText, AnnouncementPriority.Medium);
            }

            return;
        }

        if (state.Text.Length < MinimumTyped) {
            Stop();
            // It was about what was there before.
            ShowProblem(String.Empty);
            return;
        }

        if (workspace is null) {
            Refuse(NoFolderText, canSay: false);
            return;
        }

        await RunAsync(workspace, state, isAsked: false);
    }

    private async void OnTypingPaused(object? sender, EventArgs e) => await SearchTypedAsync();

    /// <summary>Whether a search starts by itself as the user types.</summary>
    private bool SearchesAsTyped => window.Settings.Current.Files.SearchAsYouType;

    private static string NoFolderText =>
        // TRANSLATORS: Name the menu and the command, "Open &Folder...", as you translated them.
        _("No folder is open. To open one, use Open Folder on the File menu.");

    /// <summary>
    /// Whether what <paramref name="attempt"/> has to tell may be said: not once the user typed on, with another search to
    /// come for that, which would talk over what they hear of their keys.
    /// </summary>
    private bool CanSay(SearchAttempt attempt) => !SearchesAsTyped || pane.State == attempt.State;

    /// <summary>Searches for what <paramref name="state"/> says, in place of the search under way, to its end.</summary>
    private async Task RunAsync(IWorkspace workspace, SearchState state, bool isAsked) {
        running?.Source.Cancel();
        using CancellationTokenSource source = new();
        SearchAttempt attempt = new(workspace, state, isAsked, source);
        running = attempt;
        last = null;
        searched = workspace;
        var query = ReadQuery(workspace, state);
        ForgetPlace();
        ShowProblem(String.Empty);
        try {
            pane.Results.Clear();
            Progress.Start();
            ShowNote();
            // A copy: the settings may change meanwhile.
            string[] excludes = [.. window.Settings.Current.Files.Excludes];
            SearchSummary summary;
            try {
                summary = await Task.Run(() => SearchAsync(workspace, query, excludes, source.Token), source.Token);
            } finally {
                // Before the end is said: a user on the button hears its name first. Another search goes on with its own.
                if (ReferenceEquals(running, attempt)) {
                    Progress.End();
                }
            }

            source.Token.ThrowIfCancellationRequested();
            last = attempt;
            failure = null;
            window.RipgrepController.NoteFound();
            End(attempt, Describe(summary));
        } catch (Exception) when (source.IsCancellationRequested) {
            // Whoever stopped it says what there is to say, even when it failed at the same time.
        } catch (SearchException error) {
            logger.Information(error, "ripgrep refused the search");
            failure = null;
            // It found the program, though not the files.
            window.RipgrepController.NoteFound();
            pane.ShowStatus(String.Empty);
            Refuse(
                // TRANSLATORS: {0} is what the search program says is wrong, in English, such as "unclosed group".
                _("There's a mistake in the regular expression or in a file pattern. Ripgrep says: {0}", error.Message),
                // As the user types, the group may only not be closed yet.
                canSay: attempt.IsAsked && CanSay(attempt),
                isMistake: true
            );
        } catch (WorkspaceException error) when (error.Error == WorkspaceError.ToolMissing) {
            logger.Warning(error, "Unable to search {Folder}", workspace.Root);
            pane.ShowStatus(FailureMessages.RipgrepMissing);
            if (IsNews(attempt, FailureMessages.RipgrepMissing)) {
                // It tells the user by itself.
                window.RipgrepController.TellMissing(window);
            }
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to search {Folder}", workspace.Root);
            var message = FailureMessages.Search(workspace.Root, error.Error);
            if (IsNews(attempt, message)) {
                End(attempt, message);
            } else {
                pane.ShowStatus(message);
            }
        } finally {
            if (ReferenceEquals(running, attempt)) {
                running = null;
            }

            attempt.Ended.SetResult();
        }
    }

    /// <summary>
    /// Stops the search under way, if there is one, as the user asks for it or leaves a single character of its text, the page
    /// is hidden or the window closes. What the tree shows of it stays, nothing more comes, and the page says that it was
    /// stopped. None starts by itself either until the user types again, be it the same text. Nothing is announced.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    internal bool Stop() {
        typing.Stop();
        if (running is not { } attempt) {
            return false;
        }

        running = null;
        attempt.Source.Cancel();
        if (window.IsOpen) {
            pane.Results.DropComing();
            ShowNote();
            Progress.End();
            pane.ShowStatus(StoppedText);
        }

        return true;
    }

    /// <summary>
    /// The user stops the search, or hides the page: stops the one under way, and clears the page if they have just emptied the
    /// field, since the typing pause that would have done it doesn't come anymore.
    /// </summary>
    /// <returns>What to tell them of it; empty for nothing.</returns>
    internal string Leave() {
        var isEmptied = typing.IsRunning && SearchesAsTyped && pane.State.Text.Length == 0;
        var message = Stop() ? StoppedText : String.Empty;
        if (!isEmptied || !ClearEmptied()) {
            return message;
        }

        return message.Length == 0 ? ClearedText : Sentences.Join(message, ClearedText);
    }

    /// <summary>The window goes: stops the search under way, and its timers.</summary>
    public void Dispose() {
        Stop();
        typing.Dispose();
        Progress.Dispose();
    }

    /// <summary>The window shows another folder: stops the search under way, and takes the results of the last one away.</summary>
    internal void Forget() => Clear();

    /// <summary>Clears the page, as the user emptied the field and typed nothing more.</summary>
    /// <returns>Whether it showed anything of a search.</returns>
    private bool ClearEmptied() {
        // Every search has its line above the results, but for one that found a mistake.
        var isAnythingShown = pane.StatusText.Length > 0 || isMistakeShown;
        Clear(isOpeningWanted: openings != openingsAsTyped);
        return isAnythingShown;
    }

    /// <summary>
    /// Stops the search under way, and leaves the page as before the first one: no results, and nothing said of any. The focus
    /// stays where it is, in the tree too. Nothing is announced.
    /// </summary>
    /// <param name="isOpeningWanted">Whether a match whose file is still being read opens all the same.</param>
    private void Clear(bool isOpeningWanted = false) {
        Stop();
        if (!pane.IsBuilt) {
            return;
        }

        last = null;
        ForgetPlace(isOpeningWanted);
        ShowProblem(String.Empty);
        pane.ShowStatus(String.Empty);
        pane.Results.Clear();
        ShowNote();
    }

    /// <summary>
    /// Go, Next Search Result, or Previous: opens the match after the one opened last, or before it, among those found so
    /// far, going on from the other end, which it says, and selects it in the tree. Another match the user selected in the
    /// tree since is opened itself; from a file selected there, it's the first of its matches, or the one before them; from the
    /// item for the rest of a file's, the first of those not shown, or the one before it. With none of these, it starts from the
    /// first result, or the last.
    /// </summary>
    internal async Task GoAsync(bool forward) {
        var selected = pane.Results.Selected;
        var isChosen = selected is not null && !ReferenceEquals(selected, settled);
        if (isChosen && selected!.Match is not null) {
            await OpenAsync(selected);
            return;
        }

        var (match, isWrapped) = pane.Results.FindMatch(isChosen ? selected : current, forward);
        if (match is null) {
            RefuseNoResults();
            return;
        }

        await OpenAsync(match, !isWrapped ? null
            : forward
                // TRANSLATORS: Next Search Result passed the last result and went on from the first.
                ? _("Wrapped to the first result.")
                // TRANSLATORS: Previous Search Result passed the first result and went on from the last.
                : _("Wrapped to the last result."));
    }

    /// <summary>Says that there's no result to go to.</summary>
    internal void RefuseNoResults() =>
        // TRANSLATORS: Said for Next Search Result or Previous Search Result.
        window.Announcer.Announce(_("No search results."), AnnouncementPriority.Medium);

    /// <summary>
    /// Opens the file of <paramref name="node"/>, a match, as every file opens, or goes to its tab, and selects the match
    /// in the editor, which has the focus then, and in the tree. When the user went on before the file was read, to
    /// another match, file, line, search or tab, it doesn't open.
    /// </summary>
    /// <remarks>
    /// The screen reader reads the editor as the focus comes to it, or to another tab. In the editor that has the focus
    /// already, only the selection changes, as with Find Next, so the match's line is announced as Find Next does
    /// (<see cref="FindReplaceController.AnnounceMatch"/>).
    /// </remarks>
    /// <param name="node">The match.</param>
    /// <param name="message">What to say once it's there, before its line if that is announced; null for nothing.</param>
    internal async Task OpenAsync(SearchResultNode node, string? message = null) {
        ArgumentNullException.ThrowIfNull(node);
        if (searched is not { } workspace || node.Match is not { } match) {
            return;
        }

        var opening = ++openings;
        var place = window.NotePlaceChosen();
        var before = (current, settled);
        current = node;
        settled = pane.Results.Selected;
        // A search stopped while the file is read keeps only the files that have their items.
        pane.Results.GetItem(node.File!);
        // It was about the match before.
        window.ShowMessage(String.Empty);
        var tab = window.Tabs.Current;
        var wasFocused = tab?.Editor.HasFocus == true;
        var page = await window.OpenFileAsync(
            workspace,
            workspace.Combine(workspace.Root, match.Path),
            () => {
                if (!IsWanted()) {
                    // Its tab may be closed by now.
                    return false;
                }

                // The focus may have moved while the file was read.
                wasFocused = tab?.Editor.HasFocus == true;
                return true;
            }
        );
        if (opening != openings || !window.IsOpen) {
            return;
        }

        if (page is null && !IsWanted()) {
            // The user went elsewhere: the next one asked for is this one again, unless the results have gone.
            if (ReferenceEquals(current, node)) {
                (current, settled) = before;
            }

            return;
        }

        // Only now that the focus has left the tree, if it was there, or a screen reader would read the item first; and
        // before the match is selected in the editor, whose events then come last. A file that didn't open is selected
        // too: the user sees which one it is. The results may have gone meanwhile.
        if (ReferenceEquals(current, node) && ReferenceEquals(pane.Results.Selected, settled)) {
            pane.Results.Select(node);
            settled = node;
        }

        if (message is not null) {
            window.ShowMessage(message);
        }

        if (page is not null) {
            var (start, end) = FindRange(page, match);
            page.Select(start, end);
            if (wasFocused && ReferenceEquals(page, tab) && window.FindReplace.IsMatchAnnouncedFromEditor) {
                window.FindReplace.AnnounceMatch(page, start, message);
                return;
            }
        }

        if (message is not null) {
            window.Announcer.Announce(message, AnnouncementPriority.Medium);
        }

        // First whether the window is there: nothing of it can be asked once it has gone.
        bool IsWanted() => window.IsOpen
            && opening == openings
            && place == window.PlacesChosen
            && ReferenceEquals(window.Tabs.Current, tab);
    }

    /// <summary>
    /// Where <paramref name="match"/> is in <paramref name="page"/>'s text now, which may have changed since the search:
    /// its line and column, each taken to the nearest the text has, and its length, which stays on the line unless
    /// that still has what the search read there, since only then can the match go past its end.
    /// </summary>
    internal static (int Start, int End) FindRange(EditorPage page, SearchMatch match) {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(match);

        var lines = page.Lines;
        var start = page.PositionOf(match.Line - 1, match.Column - 1);
        var line = lines.GetLine(start);
        var lineStart = lines.GetLineStart(line);
        var lineLength = lines.GetLineLength(line);
        var isAsFound = match.IsOn(page.GetText(lineStart, lineLength), page.Document.Format.CodePage);
        return (start, Math.Min(start + match.Length, isAsFound ? lines.Length : lineStart + lineLength));
    }

    /// <summary>
    /// Edit, Copy from the tree: puts the selected match's whole line, or the selected file's full path, on the clipboard,
    /// and says so, since a screen reader reads nothing by itself as a tree's item is copied.
    /// </summary>
    /// <remarks>
    /// The line is the one the search found, which the tree shows, even if the file changed since. Only for one the
    /// tree doesn't show whole, or with characters ripgrep couldn't read, is it read again: from the file's tab or, when
    /// there's none or its line is another, from the disk. When it's on neither, the user is told. Whatever goes on the
    /// clipboard meanwhile, from here, the editor or another program, is newer, and stays.
    /// </remarks>
    internal async Task CopyAsync() {
        if (searched is not { } workspace || pane.Results.Selected is not { IsRest: false } node) {
            return;
        }

        var copy = ++copies;
        var path = workspace.Combine(workspace.Root, node.Path);
        if (node.Match is not { } match) {
            PutOnClipboard(path, Sentences.CopiedPath(node.Name));
            return;
        }

        var line = match.IsPreviewExact ? match.Preview : FindLineInTab(workspace, path, match);
        if (line is null) {
            var token = window.DisposedToken;
            WorkspaceError? failure = null;
            var clipboard = SystemClipboard.ChangeNumber;
            try {
                line = await Task.Run(() => ReadLineAsync(workspace, path, match, token), token);
            } catch (OperationCanceledException) {
                return;
            } catch (WorkspaceException error) {
                logger.Warning(error, "Unable to read {Path} to copy a line of it", path);
                failure = error.Error;
            }

            if (copy != copies || !window.IsOpen) {
                return;
            }

            if (clipboard != SystemClipboard.ChangeNumber) {
                logger.Information("Not copying a line of {Path}: something else was copied while it was read", path);
                return;
            }

            if (line is null) {
                window.ShowError(failure is { } reason
                    ? DocumentService.OpenFailureMessage(node.Name, reason)
                    // TRANSLATORS: {0} is the number of a line, {1} a file's name. Said when a line found by a search was to
                    // be copied, and the file has another one there now.
                    : _("Line {0} of {1} has changed since the search.", match.Line, node.Name));
                return;
            }
        }

        // TRANSLATORS: Said once a line that a search found is on the clipboard: {0} is its number.
        PutOnClipboard(line, _("Copied line {0}.", match.Line));
    }

    /// <summary>Says why there's nothing to copy in the tree.</summary>
    internal void RefuseCopy() {
        if (pane.Results.Files.Count == 0) {
            RefuseNoResults();
        } else {
            // TRANSLATORS: Said for Copy in the results of a search: result is a match found, or a file it's in.
            window.Announcer.Announce(_("No result is selected."), AnnouncementPriority.Medium);
        }
    }

    private void PutOnClipboard(string text, string message) {
        if (SystemClipboard.TrySetText(text)) {
            window.Announcer.Announce(message, AnnouncementPriority.Medium);
        } else {
            window.ShowError(FailureMessages.ClipboardInUse);
        }
    }

    /// <summary>The line of <paramref name="match"/> in its file's tab; null when it isn't open, or has another line there.</summary>
    private string? FindLineInTab(IWorkspace workspace, string path, SearchMatch match) {
        if (window.Tabs.Find(workspace.Kind, path) is not { } page || match.Line > page.Lines.LineCount) {
            return null;
        }

        var lines = page.Lines;
        var line = page.GetText(lines.GetLineStart(match.Line - 1), lines.GetLineLength(match.Line - 1));
        return match.IsOn(line, page.Document.Format.CodePage) ? line : null;
    }

    /// <summary>The line of <paramref name="match"/> in its file on the disk; null when it has another line there.</summary>
    private static async Task<string?> ReadLineAsync(
        IWorkspace workspace,
        string path,
        SearchMatch match,
        CancellationToken cancellationToken
    ) {
        var bytes = await workspace.ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        var file = TextFileDecoder.Decode(bytes);
        LineMap lines = new(file.Text);
        if (match.Line > lines.LineCount) {
            return null;
        }

        var line = file.Text.Substring(lines.GetLineStart(match.Line - 1), lines.GetLineLength(match.Line - 1));
        return match.IsOn(line, file.Format.CodePage) ? line : null;
    }

    /// <summary>
    /// Shows on the page, or takes away, that results may be on other lines, as a file among them is open with unsaved
    /// changes: the search read the files on disk. The window calls it whenever a document may have changed.
    /// </summary>
    internal void ShowNote() {
        if (!window.IsOpen || !pane.IsBuilt) {
            return;
        }

        var isNeeded = searched is { } workspace && pane.Results.Files.Count > 0 && window.Tabs.Pages.Any(page =>
            page.Document is { IsModified: true, Path: { } path, Workspace: { } own }
            && own.Kind == workspace.Kind
            && workspace.IsUnder(path, workspace.Root)
            && pane.Results.HasFile(workspace.GetRelativePath(path), workspace.PathComparison));
        pane.ShowNote(isNeeded
            // TRANSLATORS: Shown and said after "{0} results in {1}.", of a search in the open folder's files: the
            // search read the files as they are on disk.
            ? _("Unsaved changes may have moved results.")
            : String.Empty);
    }

    /// <summary>
    /// The results go: no match of theirs is the current one, and none being opened is waited for, unless
    /// <paramref name="isOpeningWanted"/>.
    /// </summary>
    private void ForgetPlace(bool isOpeningWanted = false) {
        if (!isOpeningWanted) {
            openings++;
        }

        current = null;
        settled = null;
    }

    /// <summary>What the user is told of a search that got to its end.</summary>
    internal static string Describe(SearchSummary summary) {
        ArgumentNullException.ThrowIfNull(summary);

        if (summary.ResultCount == 0) {
            return _("No results.");
        }

        var results = Shown(summary.ResultCount);
        var files = DescribeFiles(summary.FileCount);
        return summary.IsLimitReached
            // TRANSLATORS: Said once a search found the most results it gives, so there may be more: {0} is that number,
            // 20,000, and {1} is "{0} files", translated with its own plurals.
            ? _("Stopped at {0} results in {1}.", results, files)
            // TRANSLATORS: Said once a search has ended: {0} is how many matches it found, and {1} is "{0} files",
            // translated with its own plurals.
            : _n("{0} result in {1}.", "{0} results in {1}.", summary.ResultCount, results, files);
    }

    /// <summary>"3 files", as it stands after "in" in the sentences on a search's results.</summary>
    internal static string DescribeFiles(int count) =>
        // TRANSLATORS: Takes the place of {1} in "{0} results in {1}.", "{0} results in {1} so far." and "Stopped at {0} results
        // in {1}.": write it in the form it has there, with a preposition that is joined to the number. {0} is how many files.
        _pn("search results", "{0} file", "{0} files", count, Shown(count));

    private static string Shown(int count) => count.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>What <paramref name="state"/>, the page's fields, asks for in <paramref name="workspace"/>'s files.</summary>
    private static SearchQuery ReadQuery(IWorkspace workspace, SearchState state) {
        // This machine's folders are Windows'; a remote one's are Linux', where a name may have a backslash in it.
        var hasWindowsPaths = workspace.Kind == WorkspaceKind.Local;
        return new SearchQuery(state.Text) {
            MatchCase = state.MatchCase,
            WholeWord = state.WholeWord,
            IsRegularExpression = state.RegularExpression,
            Include = SearchPatterns.Read(state.Include, hasWindowsPaths),
            Exclude = SearchPatterns.Read(state.Exclude, hasWindowsPaths),
        };
    }

    /// <summary>
    /// Searches, off the GUI thread, and has each batch shown before it asks for the next.
    /// </summary>
    private async Task<SearchSummary> SearchAsync(
        IWorkspace workspace,
        SearchQuery query,
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) {
        SearchSummary? summary = null;
        await foreach (var batch in workspace.SearchAsync(query, excludes, cancellationToken).ConfigureAwait(false)) {
            summary = batch.Summary;
            if (batch.Files.Count > 0) {
                await ShowAsync(workspace, batch.Files, cancellationToken).ConfigureAwait(false);
            }
        }

        return summary ?? throw new InvalidOperationException("The search ended without its summary.");
    }

    /// <summary>
    /// Has the GUI thread show <paramref name="found"/>, and completes once it has, unless the search was stopped before
    /// its turn came.
    /// </summary>
    private async Task ShowAsync(IWorkspace workspace, IReadOnlyList<SearchFileResult> found, CancellationToken cancellationToken) {
        TaskCompletionSource shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var isPosted = Application.TryPost(async () => {
            try {
                if (!cancellationToken.IsCancellationRequested && window.IsOpen) {
                    var showing = pane.Results.AppendAsync(workspace, found);
                    ShowNote();
                    await showing;
                }

                shown.SetResult();
            } catch (Exception error) {
                shown.SetException(error);
            }
        });
        if (isPosted) {
            // The app may end before the turn comes.
            await shown.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether to tell the user of <paramref name="message"/>, why <paramref name="attempt"/> failed: they asked, or don't know
    /// yet. While they type on, the search to come tells them, even one for the same.
    /// </summary>
    private bool IsNews(SearchAttempt attempt, string message) {
        if (!CanSay(attempt)) {
            return false;
        }

        var isNews = attempt.IsAsked || !String.Equals(failure, message, StringComparison.Ordinal);
        failure = message;
        return isNews;
    }

    /// <summary>
    /// <paramref name="attempt"/> has ended: shows and says how, and the note after it, if there is one. While the user types
    /// on, it's only shown, and said if they come back to the same.
    /// </summary>
    private void End(SearchAttempt attempt, string message) {
        if (!window.IsOpen) {
            return;
        }

        pane.ShowStatus(message);
        if (CanSay(attempt)) {
            window.Announcer.Announce(pane.StatusText, AnnouncementPriority.Medium);
        } else {
            attempt.Unsaid = pane.StatusText;
        }
    }

    /// <summary>The search didn't run: shows why beside the field, and says it if <paramref name="canSay"/>.</summary>
    private void Refuse(string message, bool canSay, bool isMistake = false) {
        if (!window.IsOpen) {
            return;
        }

        ShowProblem(message, isMistake);
        if (canSay) {
            window.Announcer.Announce(message, AnnouncementPriority.Medium);
        }
    }

    /// <summary>
    /// Shows <paramref name="message"/> beside the field, or takes away what is there if it's empty;
    /// <paramref name="isMistake"/> if a search found it in what was typed.
    /// </summary>
    private void ShowProblem(string message, bool isMistake = false) {
        isMistakeShown = isMistake;
        pane.ShowProblem(message);
    }
}
