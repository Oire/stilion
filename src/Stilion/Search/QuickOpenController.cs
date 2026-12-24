using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Serilog;
using WxKit;

namespace Oire.Stilion.Search;

/// <summary>
/// Go, Go to File, which is Quick Open, in a main window: lists the files in a <see cref="QuickOpenDialog"/>, those
/// opened lately first, and opens the one chosen, at the line typed after its name.
/// </summary>
/// <remarks>
/// <para>
/// The files opened lately are those open in the window, the one used last first, then those of File, Open Recent that are
/// there still; the current one comes last among them, as the user is in it already. With a folder open, only its own
/// recent files count, and only those a search would find; an open file is listed wherever it is, since choosing
/// it only goes to its tab. The folder's other files (<see cref="ProjectFileList"/>) follow.
/// </para>
/// <para>
/// When the folder's files can't be listed, as without ripgrep, the files opened lately are listed alone, and the user
/// hears why, once each time the dialog opens. A dialog open while the window's folder changes closes: what it lists is of
/// the folder before. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class QuickOpenController: IDisposable {
    private readonly MainWindow window;
    private readonly ILogger logger = Log.ForContext<QuickOpenController>();

    /// <summary>The recent files found on the disk since the dialog opened, their paths full ones.</summary>
    private readonly HashSet<string> there = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The dialog while it's open; null otherwise.</summary>
    private QuickOpenDialog? dialog;

    /// <summary>The recent files that may be listed in the open dialog, the most recent first.</summary>
    private IReadOnlyList<string> recent = [];

    /// <summary>Whether the user was told why the folder's files aren't in the open dialog.</summary>
    private bool isTold;

    /// <summary>How many files were chosen, so one that took its time to be read knows that the user went on.</summary>
    private int openings;

    /// <summary>Finds files for <paramref name="window"/>, in the folder <see cref="Files"/> follows.</summary>
    public QuickOpenController(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        this.window = window;
        Files = new ProjectFileList(() => window.Settings.Current.Files.Excludes);
        Files.Changed += (_, _) => OnFilesChanged();
    }

    /// <summary>The files of the window's folder.</summary>
    internal ProjectFileList Files { get; }

    /// <summary>
    /// Shows the dialog and gives what closed it, <see cref="StandardId.Ok"/> once a file was chosen; tests replace it,
    /// since the dialog waits for the user.
    /// </summary>
    internal Func<QuickOpenDialog, int> ShowDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// Shows the dialog, and opens the file chosen, or goes to the line of the current one. Canceled, the focus goes back
    /// where it was.
    /// </summary>
    internal async Task ShowAsync() {
        if (dialog is not null) {
            return;
        }

        var focused = MainWindow.FindFocusToGiveBack();
        var page = window.Tabs.Current;
        var workspace = Files.Workspace;
        there.Clear();
        isTold = false;
        recent = [
            .. window.Recent.Files.Where(path =>
                window.Tabs.Find(WorkspaceKind.Local, path) is null && (workspace is null || IsInFolder(workspace, WorkspaceKind.Local, path))),
        ];
        Files.Use();
        QuickOpenChoice? choice = null;
        try {
            using QuickOpenDialog shown = new(
                window,
                workspace,
                ListFiles(),
                Files.IsListing,
                page?.DocumentName,
                window.Announcer
            );
            dialog = shown;
            // Before the dialog closes: the screen reader reads the editor's line as the focus comes back to it.
            shown.ItemChosen += (_, _) => GoInCurrent(shown.Chosen, page);
            foreach (var path in recent) {
                CheckRecent(path, shown);
            }

            if (ShowDialog(shown) == StandardId.Ok) {
                choice = shown.Chosen;
            }
        } finally {
            dialog = null;
            Files.Release();
        }

        // Another folder opened meanwhile, whose tree takes the focus.
        if (!window.IsOpen || !ReferenceEquals(Files.Workspace, workspace)) {
            return;
        }

        if (choice is null) {
            window.FocusAgain(focused);
        } else if (choice.File is null) {
            // The caret is there already.
            if (page is not null && window.Tabs.Pages.Contains(page)) {
                window.Tabs.Select(page);
            }
        } else {
            await OpenAsync(choice.File, choice, page);
        }
    }

    /// <summary>Stops listing the files, as the window closes.</summary>
    public void Dispose() => Files.Dispose();

    /// <summary>
    /// Opens <paramref name="file"/> as every file opens, or goes to its tab, and to the line of <paramref name="choice"/>.
    /// When the user went on before it was read, to another file, tab or folder, it doesn't open.
    /// </summary>
    private async Task OpenAsync(QuickOpenFile file, QuickOpenChoice choice, EditorPage? current) {
        var opening = ++openings;
        var folder = Files.Workspace;
        // It may be another by now, as when the command line opened a file.
        var tab = window.Tabs.Current;
        var isMoved = IsPageOf(current, file);
        var page = await window.OpenFileAsync(
            file.Workspace ?? window.WorkspaceOf(file.Path),
            file.Path,
            () => opening == openings
                && window.IsOpen
                && ReferenceEquals(window.Tabs.Current, tab)
                && ReferenceEquals(Files.Workspace, folder)
        );
        if (page is not null && !isMoved && window.IsOpen && !page.IsDisposed) {
            GoTo(page, choice);
        }
    }

    /// <summary>Goes to the line of <paramref name="choice"/> when its file is the one <paramref name="page"/> shows, the current one.</summary>
    private static void GoInCurrent(QuickOpenChoice? choice, EditorPage? page) {
        if (choice is not null && page is { IsDisposed: false } && (choice.File is null || IsPageOf(page, choice.File))) {
            GoTo(page, choice);
        }
    }

    /// <summary>
    /// Moves the caret of <paramref name="page"/> to the line and column of <paramref name="choice"/>, each taken to the
    /// nearest the text has, as from the command line; without a line, it stays where it is.
    /// </summary>
    private static void GoTo(EditorPage page, QuickOpenChoice choice) {
        if (choice.Line is { } line) {
            page.GoToPosition(page.PositionOf(line - 1, (choice.Column ?? 1) - 1));
        }
    }

    private static bool IsPageOf(EditorPage? page, QuickOpenFile file) =>
        page is not null && page.Document.IsFile(file.Workspace?.Kind ?? WorkspaceKind.Local, file.Path);

    private static bool IsInFolder(IWorkspace workspace, WorkspaceKind kind, string path) =>
        workspace.Kind == kind && workspace.IsUnder(path, workspace.Root);

    /// <summary>Looks whether the recent file at <paramref name="path"/> is there still, and has <paramref name="shown"/> list it then.</summary>
    /// <remarks>
    /// Each on its own: one on a network share that doesn't answer keeps no other waiting. What it throws is reported as
    /// any event handler's.
    /// </remarks>
    private async void CheckRecent(string path, QuickOpenDialog shown) {
        if (await window.IsFileThereAsync(path) && ReferenceEquals(dialog, shown)) {
            there.Add(path);
            shown.ShowFiles(ListFiles(), Files.IsListing);
        }
    }

    private void OnFilesChanged() {
        if (dialog is not { } shown) {
            return;
        }

        if (!ReferenceEquals(Files.Workspace, shown.Folder)) {
            logger.Information("Closing Quick Open: the window shows another folder");
            if (shown.IsModal) {
                shown.EndModal(StandardId.Cancel);
            }

            return;
        }

        shown.ShowFiles(ListFiles(), Files.IsListing);
        if (!Files.IsListing && Files.Workspace is { } workspace) {
            TellResult(workspace, Files.Error);
        }
    }

    /// <summary>The folder's files were listed, or weren't for <paramref name="error"/>: tells the user why, once.</summary>
    private void TellResult(IWorkspace workspace, WorkspaceError? error) {
        if (error is null) {
            window.RipgrepController.NoteFound();
            return;
        }

        if (isTold) {
            return;
        }

        isTold = true;
        if (error == WorkspaceError.ToolMissing) {
            // It tells the user by itself.
            window.RipgrepController.TellMissing(window);
        } else {
            window.Say(FailureMessages.Search(workspace.Root, error.Value));
        }
    }

    /// <summary>What the dialog lists now: the files opened lately, then the folder's others.</summary>
    private IReadOnlyList<FilterListItem> ListFiles() {
        var workspace = Files.Workspace;
        List<FilterListItem?> first = [];
        // Where in the first ones each file of the folder goes, by its path.
        Dictionary<string, int> places = new(
            StringComparer.FromComparison(workspace?.PathComparison ?? StringComparison.OrdinalIgnoreCase)
        );

        void AddPage(EditorPage page) {
            if (page.Document is not { Path: { } path, Workspace: { } own }) {
                return;
            }

            if (workspace is not null && IsInFolder(workspace, own.Kind, path)) {
                var relative = workspace.GetRelativePath(path);
                places[relative] = first.Count;
                first.Add(ProjectFileList.ItemOf(workspace, relative));
            } else {
                first.Add(ItemOf(own, own, path));
            }
        }

        var current = window.Tabs.Current;
        foreach (var page in window.Tabs.RecentlyUsed.Where(page => !ReferenceEquals(page, current))) {
            AddPage(page);
        }

        foreach (var path in recent) {
            if (workspace is null) {
                if (there.Contains(path)) {
                    first.Add(ItemOf(null, window.WorkspaceOf(path), path));
                }
            } else if (workspace.GetRelativePath(path) is var relative && places.TryAdd(relative, first.Count)) {
                // Only ripgrep knows whether it's ignored: it's listed with the others or, when they can't be, by itself.
                first.Add(Files.Error is not null && there.Contains(path) ? ProjectFileList.ItemOf(workspace, relative) : null);
            }
        }

        if (current is not null) {
            AddPage(current);
        }

        List<FilterListItem> others = new(Files.Files.Count);
        foreach (var file in Files.Files) {
            if (places.TryGetValue(file.SearchedText, out var place)) {
                first[place] = file;
            } else {
                others.Add(file);
            }
        }

        return [.. first.OfType<FilterListItem>(), .. others];
    }

    /// <summary>The item for the file at <paramref name="path"/>, outside the open folder, with its whole folder.</summary>
    /// <param name="own">The workspace it's open through; null for a recent file.</param>
    /// <param name="paths">What reads its path.</param>
    /// <param name="path">Its full path.</param>
    private static FilterListItem ItemOf(IWorkspace? own, IWorkspace paths, string path) =>
        new(paths.GetName(path), paths.GetParent(path), new QuickOpenFile(own, path)) { SearchedText = path };
}
