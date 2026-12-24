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
/// run, is said once and shown on the page; nothing is said before that.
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

    /// <summary>Searches <paramref name="window"/>'s folder whenever <paramref name="pane"/>, its search page, asks.</summary>
    public SearchController(MainWindow window, SearchPane pane) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pane);

        this.window = window;
        this.pane = pane;
        FindWorkspace = () => window.Workspace;
        pane.SearchRequested += async (_, _) => await SearchAsync();
    }

    /// <summary>The folder to search, the window's, null when none is open; tests replace it, to give the results.</summary>
    internal Func<IWorkspace?> FindWorkspace { get; set; }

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
        using CancellationTokenSource current = new();
        running = current;
        pane.ShowProblem(String.Empty);
        // TRANSLATORS: Shown on the search page until the search has ended.
        pane.ShowStatus(_("Searching..."));
        try {
            // The search starts meanwhile: many results take a while to go.
            var clearing = pane.ClearAsync();
            // A copy: the settings may change meanwhile.
            string[] excludes = [.. window.Settings.Current.Files.Excludes];
            var summary = await Task.Run(() => RunAsync(workspace, query, excludes, clearing, current.Token), current.Token);
            current.Token.ThrowIfCancellationRequested();
            window.RipgrepController.NoteFound();
            End(Describe(summary));
        } catch (Exception) when (current.IsCancellationRequested) {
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
            if (ReferenceEquals(running, current)) {
                running = null;
            }
        }
    }

    /// <summary>
    /// Stops the search under way, if there is one, as the page is hidden or the window closes. What it found stays, and
    /// the page says that it was stopped.
    /// </summary>
    internal void Stop() {
        if (running is not { } current) {
            return;
        }

        running = null;
        current.Cancel();
        if (window.IsOpen) {
            // TRANSLATORS: Shown on the search page when the user hid it before the search had ended.
            pane.ShowStatus(_("The search was stopped."));
        }
    }

    /// <summary>The window shows another folder: stops the search under way, and takes the results of the last one away.</summary>
    /// <remarks>The last of many results may go after it returns: nothing depends on when.</remarks>
    internal async void Forget() {
        Stop();
        if (!pane.IsBuilt) {
            return;
        }

        pane.ShowProblem(String.Empty);
        pane.ShowStatus(String.Empty);
        await pane.ClearAsync();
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

    /// <summary>The search has ended: shows and says how.</summary>
    private void End(string message) {
        if (!window.IsOpen) {
            return;
        }

        pane.ShowStatus(message);
        window.Announcer.Announce(message, AnnouncementPriority.Medium);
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
