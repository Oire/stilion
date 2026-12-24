using System.Globalization;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Panes;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Search;

/// <summary>
/// Searches the files of a main window's open folder for what its <see cref="SearchPane"/> asks, through the
/// folder's <see cref="IWorkspace"/>, and has the page show the results as they come. How it ended, or why it didn't
/// run, is said once and shown on the page; nothing is said before that. It also opens the matches: the one asked for in
/// the tree, and the next or previous one from anywhere in the window (<see cref="GoAsync"/>).
/// </summary>
/// <remarks>
/// The search runs in the background. Each batch goes to the GUI thread, and the next is asked for only once it's shown,
/// so the window takes keys between them however fast ripgrep is. Another search, another folder, hiding the panel
/// and closing the window stop the one under way (<see cref="Stop"/>), and what it still had to show is dropped. Every
/// member must be called on the GUI thread.
/// </remarks>
internal sealed class SearchController {
    private readonly MainWindow window;
    private readonly SearchPane pane;
    private readonly ILogger logger = Log.ForContext<SearchController>();

    /// <summary>What stops the search under way; null while there is none.</summary>
    private CancellationTokenSource? running;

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

    /// <summary>Searches <paramref name="window"/>'s folder whenever <paramref name="pane"/>, its search page, asks.</summary>
    public SearchController(MainWindow window, SearchPane pane) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pane);

        this.window = window;
        this.pane = pane;
        FindWorkspace = () => window.Workspace;
        pane.SearchRequested += async (_, _) => await SearchAsync();
        pane.OpenRequested += async (_, match) => await OpenAsync(match);
    }

    /// <summary>The folder to search, the window's, null when none is open; tests replace it, to give the results.</summary>
    internal Func<IWorkspace?> FindWorkspace { get; set; }

    /// <summary>What the user is told of a search stopped before its end.</summary>
    internal static string StoppedText =>
        // TRANSLATORS: Shown on the search page when the user hid it before the search had ended, and said after "The panel
        // is hidden."
        _("The search was stopped.");

    /// <summary>Whether a search is under way.</summary>
    internal bool IsRunning => running is not null;

    /// <summary>
    /// Searches for what the page's fields say, in place of the search under way, and completes once this one has ended
    /// or was stopped. With nothing to search for, or no folder open, it says so, and the results there stay.
    /// </summary>
    internal async Task SearchAsync() {
        if (FindWorkspace() is not { } workspace) {
            // TRANSLATORS: Name the menu and the command, "Open &Folder...", as you translated them.
            Refuse(_("No folder is open. To open one, use Open Folder on the File menu."));
            return;
        }

        var query = ReadQuery(workspace);
        if (query.Text.Length == 0) {
            // TRANSLATORS: Said, and shown on the search page, when the field for what to search for is empty.
            Refuse(_("Type what to search for."));
            return;
        }

        running?.Cancel();
        using CancellationTokenSource source = new();
        running = source;
        searched = workspace;
        ForgetPlace();
        pane.ShowProblem(String.Empty);
        // TRANSLATORS: Shown on the search page until the search has ended.
        pane.ShowStatus(_("Searching..."));
        try {
            // The search starts meanwhile: many results take a while to go.
            var clearing = pane.ClearAsync();
            ShowNote();
            // A copy: the settings may change meanwhile.
            string[] excludes = [.. window.Settings.Current.Files.Excludes];
            var summary = await Task.Run(() => RunAsync(workspace, query, excludes, clearing, source.Token), source.Token);
            source.Token.ThrowIfCancellationRequested();
            window.RipgrepController.NoteFound();
            End(Describe(summary));
        } catch (Exception) when (source.IsCancellationRequested) {
            // Whoever stopped it says what there is to say, even when it failed at the same time.
        } catch (SearchException error) {
            logger.Information(error, "ripgrep refused the search");
            // It found the program, though not the files.
            window.RipgrepController.NoteFound();
            pane.ShowStatus(String.Empty);
            // TRANSLATORS: {0} is what the search program says is wrong, in English, such as "unclosed group".
            Refuse(_("There's a mistake in the regular expression or in a file pattern. Ripgrep says: {0}", error.Message));
        } catch (WorkspaceException error) when (error.Error == WorkspaceError.ToolMissing) {
            logger.Warning(error, "Unable to search {Folder}", workspace.Root);
            pane.ShowStatus(FailureMessages.RipgrepMissing);
            // It tells the user by itself.
            window.RipgrepController.TellMissing(window);
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to search {Folder}", workspace.Root);
            End(FailureMessages.Search(workspace.Root, error.Error));
        } finally {
            if (ReferenceEquals(running, source)) {
                running = null;
            }
        }
    }

    /// <summary>
    /// Stops the search under way, if there is one, as the page is hidden or the window closes. What it found stays, and
    /// the page says that it was stopped. Nothing is announced.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    internal bool Stop() {
        if (running is not { } source) {
            return false;
        }

        running = null;
        source.Cancel();
        if (window.IsOpen) {
            pane.ShowStatus(StoppedText);
        }

        return true;
    }

    /// <summary>The window shows another folder: stops the search under way, and takes the results of the last one away.</summary>
    /// <remarks>The last of many results may go after it returns: nothing depends on when.</remarks>
    internal async void Forget() {
        Stop();
        if (!pane.IsBuilt) {
            return;
        }

        ForgetPlace();
        pane.ShowProblem(String.Empty);
        pane.ShowStatus(String.Empty);
        var clearing = pane.ClearAsync();
        ShowNote();
        await clearing;
    }

    /// <summary>
    /// Go, Next Search Result, or Previous: opens the match after the one opened last, or before it, among those found so
    /// far, going on from the other end, which it says, and selects it in the tree. Another match the user selected in the
    /// tree since is opened itself; from a file selected there, it's the first of its matches, or the one before them. With
    /// none of these, it starts from the first result, or the last.
    /// </summary>
    internal async Task GoAsync(bool forward) {
        var selected = pane.Selected;
        var isChosen = selected is not null && !ReferenceEquals(selected, settled);
        if (isChosen && selected!.Match is not null) {
            await OpenAsync(selected);
            return;
        }

        var (match, isWrapped) = pane.FindMatch(isChosen ? selected : current, forward);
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
        settled = pane.Selected;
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
            // The user went elsewhere: the next one asked for is this one again.
            (current, settled) = before;
            return;
        }

        // Only now that the focus has left the tree, if it was there, or a screen reader would read the item first; and
        // before the match is selected in the editor, whose events then come last. A file that didn't open is selected
        // too: the user sees which one it is.
        if (ReferenceEquals(pane.Selected, settled)) {
            pane.Select(node);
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
        var found = match.Preview.AsSpan();
        found = found.StartsWith(SearchMatch.Ellipsis) ? found[SearchMatch.Ellipsis.Length..] : found;
        found = found.EndsWith(SearchMatch.Ellipsis) ? found[..^SearchMatch.Ellipsis.Length] : found;
        var isAsFound = page.GetText(lineStart, lineLength).AsSpan().Contains(found, StringComparison.Ordinal);
        return (start, Math.Min(start + match.Length, isAsFound ? lines.Length : lineStart + lineLength));
    }

    /// <summary>
    /// Shows on the page, or takes away, that results may be on other lines, as a file among them is open with unsaved
    /// changes: the search read the files on disk. The window calls it whenever a document may have changed.
    /// </summary>
    internal void ShowNote() {
        if (!window.IsOpen || !pane.IsBuilt) {
            return;
        }

        var isNeeded = searched is { } workspace && pane.Files.Count > 0 && window.Tabs.Pages.Any(page =>
            page.Document is { IsModified: true, Path: { } path, Workspace: { } own }
            && own.Kind == workspace.Kind
            && workspace.IsUnder(path, workspace.Root)
            && pane.HasFile(workspace.GetRelativePath(path), workspace.PathComparison));
        pane.ShowNote(isNeeded
            // TRANSLATORS: Shown and said after "{0} results in {1}.", of a search in the open folder's files: the
            // search read the files as they are on disk.
            ? _("Unsaved changes may have moved results.")
            : String.Empty);
    }

    /// <summary>The results go: no match of theirs is the current one, and none being opened is waited for.</summary>
    private void ForgetPlace() {
        openings++;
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
        // TRANSLATORS: Takes the place of {1} in "{0} results in {1}." and "Stopped at {0} results in {1}.": write it in the
        // form it has there, with a preposition that is joined to the number. {0} is how many files.
        var files = _pn(
            "search results",
            "{0} file",
            "{0} files",
            summary.FileCount,
            Shown(summary.FileCount)
        );
        return summary.IsLimitReached
            // TRANSLATORS: Said once a search found the most results it gives, so there may be more: {0} is that number,
            // 20,000, and {1} is "{0} files", translated with its own plurals.
            ? _("Stopped at {0} results in {1}.", results, files)
            // TRANSLATORS: Said once a search has ended: {0} is how many matches it found, and {1} is "{0} files",
            // translated with its own plurals.
            : _n("{0} result in {1}.", "{0} results in {1}.", summary.ResultCount, results, files);
    }

    private static string Shown(int count) => count.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>What the page's fields ask for, in <paramref name="workspace"/>'s files.</summary>
    private SearchQuery ReadQuery(IWorkspace workspace) {
        var state = pane.State;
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
    /// Searches, off the GUI thread, and has each batch shown before it asks for the next, once
    /// <paramref name="clearing"/> has taken the results before away.
    /// </summary>
    private async Task<SearchSummary> RunAsync(
        IWorkspace workspace,
        SearchQuery query,
        IReadOnlyList<string> excludes,
        Task clearing,
        CancellationToken cancellationToken
    ) {
        SearchSummary? summary = null;
        await foreach (var batch in workspace.SearchAsync(query, excludes, cancellationToken).ConfigureAwait(false)) {
            summary = batch.Summary;
            // For a search that found nothing too: it ends with the tree empty.
            await clearing.ConfigureAwait(false);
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
        var isPosted = Application.TryPost(() => {
            try {
                if (!cancellationToken.IsCancellationRequested && window.IsOpen) {
                    pane.Append(workspace, found);
                    ShowNote();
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

    /// <summary>The search has ended: shows and says how, and the note after it, if there is one.</summary>
    private void End(string message) {
        if (!window.IsOpen) {
            return;
        }

        pane.ShowStatus(message);
        window.Announcer.Announce(pane.StatusText, AnnouncementPriority.Medium);
    }

    /// <summary>The search didn't run: says why, and shows it beside the field.</summary>
    private void Refuse(string message) {
        if (!window.IsOpen) {
            return;
        }

        pane.ShowProblem(message);
        window.Announcer.Announce(message, AnnouncementPriority.Medium);
    }
}
