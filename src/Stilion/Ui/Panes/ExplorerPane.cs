using System.ComponentModel;
using System.Diagnostics;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.Ignoring;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The explorer, on the left of the main window: the open folder as a tree, labeled "Explorer", the
/// folder itself as its root. Folders come first, then files, each by name (<see cref="ExplorerNode.Compare"/>),
/// and what <see cref="IgnoreRules"/> hides, the exclude settings and <c>.gitignore</c>, isn't shown.
/// </summary>
/// <remarks>
/// <para>
/// A folder loads its children when it's first expanded, never earlier, through
/// <see cref="IWorkspace.ListAsync"/>: the expansion waits for them, then goes on, so the selection
/// and the focus stay where they were, and the loading says nothing. An empty folder says it's empty.
/// </para>
/// <para>
/// Enter, or a double click, on a file opens it (<see cref="OpenFile"/>), which moves the focus to its
/// editor; on a folder, it expands or collapses it. F2 renames the selected item in place, Delete
/// sends it to the Recycle Bin, asking first unless the user turned that off, and the context menu
/// (<see cref="ExplorerContextMenu"/>) makes new files and folders too.
/// </para>
/// <para>
/// The pane watches its folder (<see cref="IWorkspace.Watch"/>): a change on disk changes only the
/// items it touches, in folders already loaded, and a rescan reloads the loaded folders in place; the
/// tree is never rebuilt, and the expanded folders, the selection and the focus stay where they
/// were. A selected item deleted, moved or renamed away moves the selection to its neighbor, which is
/// said while the tree has the focus. The changes on disk and the pane's own are applied one after
/// the other, so a change of the pane's own is in the tree before the watch reports it, and the
/// report finds nothing to do. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class ExplorerPane: Panel {
    private readonly IAnnouncer announcer;
    private readonly SettingsService settings;
    private readonly ILogger logger = Log.ForContext<ExplorerPane>();
    private CancellationTokenSource? shown;
    private IWorkspaceWatch? watch;

    /// <summary>The exclude settings the folder shown is filtered with.</summary>
    private IReadOnlyList<string> excludes = [];

    /// <summary>The changes on disk and the pane's own, each started once the one before it is done.</summary>
    private readonly SerialTasks applying = new();

    /// <summary>How many renames and moves to the Recycle Bin the workspace is carrying out now.</summary>
    private int movingItems;

    /// <summary>Creates the explorer in <paramref name="parent"/>, with no folder shown.</summary>
    /// <param name="parent">The window it's in.</param>
    /// <param name="announcer">Says what the tree itself doesn't: an empty folder, a folder that couldn't be read.</param>
    /// <param name="settings">The settings, read as they're needed: whether deleting asks first.</param>
    public ExplorerPane(Window parent, IAnnouncer announcer, SettingsService settings) : base(parent) {
        ArgumentNullException.ThrowIfNull(announcer);
        ArgumentNullException.ThrowIfNull(settings);

        this.announcer = announcer;
        this.settings = settings;
        // The label first: a control takes its accessible name from the StaticText just before it.
        Heading = new StaticText(this, Title);
        Tree = new ExplorerTree(this, TreeCtrlStyle.HasButtons | TreeCtrlStyle.LinesAtRoot | TreeCtrlStyle.EditLabels);
        Tree.AccessibleName = Title;
        TextDirection.ReadLeftToRight(Tree);

        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(Heading, new SizerFlags().Border(Direction.All, FromDip(4)));
        sizer.Add(Tree, new SizerFlags(1).Expand());
        Sizer = sizer;

        ShowError = message => MessageBox.Show(
            message,
            App.Name,
            MessageDialogStyle.Ok | MessageDialogStyle.IconError,
            this
        );
        ConfirmDelete = name => QuestionDialog.AskWithCheckBox(
            this,
            new Question(
                // TRANSLATORS: {0} is the name of a file or a folder.
                _("Move {0} to the Recycle Bin?", name),
                QuestionButtons.Delete
            )
        );
        AskName = (title, initialName, check) => NameDialog.Ask(this, title, initialName, this.announcer, check);

        Tree.ItemExpanding += OnItemExpanding;
        Tree.ItemActivated += async (_, e) => {
            if (e.Item is { } item) {
                await ActivateAsync(item);
            }
        };
        Tree.ItemKeyDown += OnItemKeyDown;
        Tree.LabelEditStarting += OnLabelEditStarting;
        Tree.LabelEditEnding += OnLabelEditEnding;
        // The rename field's, whose event comes up to the tree.
        Tree.Pasting += OnPasting;
        Disposed += (_, _) => Cancel();
    }

    /// <summary>What the label says, and the tree's accessible name.</summary>
    internal static string Title =>
        // TRANSLATORS: The tree of the open folder's files. Not Windows' File Explorer.
        _("Explorer");

    /// <summary>The label before the tree, which says "Explorer".</summary>
    internal StaticText Heading { get; }

    /// <summary>The tree of the folder's files and folders.</summary>
    internal ExplorerTree Tree { get; }

    /// <summary>The workspace shown; null when no folder is.</summary>
    internal IWorkspace? Workspace { get; private set; }

    /// <summary>What the tree hides; null when no folder is shown.</summary>
    internal IgnoreRules? Rules { get; private set; }

    /// <summary>The folder's node, the tree's root; null when no folder is shown.</summary>
    internal ExplorerNode? RootNode { get; private set; }

    /// <summary>The node of the selected item; null when none is.</summary>
    internal ExplorerNode? SelectedNode => Tree.Selection is { } item ? NodeOf(item) : null;

    /// <summary>Whether the pane watches its folder for changes on disk.</summary>
    internal bool IsWatching => watch is not null;

    /// <summary>
    /// Whether a rename, or a move to the Recycle Bin, is under way in the workspace: a document saved
    /// meanwhile could write its file back where it no longer is, so none saves itself then.
    /// </summary>
    internal bool IsMovingItems => movingItems > 0;

    /// <summary>
    /// Opens a file of the workspace, from Enter or a double click on it, or once New File made it;
    /// the window sets it to open the file in a tab and give its editor the focus.
    /// </summary>
    internal Func<IWorkspace, string, Task>? OpenFile { get; set; }

    /// <summary>
    /// Raised after the pane renamed a file or folder, with the workspace, the old path and the new
    /// one: the window has the documents of the files at or under the old path follow.
    /// </summary>
    internal Action<IWorkspace, string, string>? ItemRenamed { get; set; }

    /// <summary>
    /// Raised after the pane sent a file or folder to the Recycle Bin, with the workspace and its path:
    /// the window has the documents of the files at or under it follow.
    /// </summary>
    internal Action<IWorkspace, string>? ItemDeleted { get; set; }

    /// <summary>
    /// Raised on the GUI thread with each batch of changes the pane's watch of its folder reports, and
    /// its workspace, before the tree applies it: the window has the documents of the files it touches
    /// follow them (<see cref="Documents.DiskChangeWatcher"/>), so the folder is watched once.
    /// </summary>
    internal Action<IWorkspace, IReadOnlyList<WorkspaceChange>>? ChangesOnDisk { get; set; }

    /// <summary>Tells the user something went wrong; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// Asks "Move X to the Recycle Bin?" for the item named so, with a "Don't ask again" check box, and
    /// says whether the answer was yes and whether the box was checked; tests replace it, since the
    /// question waits for the user.
    /// </summary>
    internal Func<string, (bool IsYes, bool IsChecked)> ConfirmDelete { get; set; }

    /// <summary>
    /// Asks for a new item's name (<see cref="NameDialog"/>), with the dialog's title, the name filled
    /// in at first, and what says what's wrong with a name, and gives the name, or null when the user
    /// canceled; tests replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<string, string, Func<string, string?>, string?> AskName { get; set; }

    /// <summary>Puts text on the clipboard, saying whether it could; tests replace it, so they never touch the user's clipboard.</summary>
    internal Func<string, bool> SetClipboardText { get; set; } = SystemClipboard.TrySetText;

    /// <summary>Shows a file or folder selected in File Explorer, saying whether it could; tests replace it.</summary>
    internal Func<string, bool> RevealInFileExplorer { get; set; } = ShowInFileExplorer;

    /// <summary>
    /// Shows <paramref name="workspace"/>'s folder, in place of what was shown: reads what it hides,
    /// with <paramref name="excludes"/>, then makes the folder the root and expands it, which loads
    /// its files and folders, and selects it, and starts watching it. The focus stays where it is.
    /// </summary>
    /// <param name="workspace">The workspace, which every file and folder is read through.</param>
    /// <param name="excludes">The exclude settings, git patterns relative to the folder.</param>
    public async Task ShowFolderAsync(IWorkspace workspace, IEnumerable<string> excludes) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(excludes);

        Clear();
        CancellationTokenSource source = new();
        shown = source;
        Workspace = workspace;
        this.excludes = [.. excludes];
        // Windows' file systems ignore letter case, and git there too (core.ignoreCase): the
        // workspace says which.
        var rules = await IgnoreRules.LoadAsync(workspace, this.excludes, source.Token);
        if (source.IsCancellationRequested || IsDisposed) {
            return;
        }

        Rules = rules;
        ExplorerNode root = new(workspace.Root, workspace.DisplayName, isFolder: true, parent: null);
        root.Item = Tree.AddRoot(root.Name, data: root);
        Tree.SetItemHasChildren(root.Item.Value);
        RootNode = root;
        Tree.SelectItem(root.Item.Value);
        StartWatching(workspace);
        await ExpandAsync(root);
    }

    /// <summary>
    /// Filters the folder shown with <paramref name="newExcludes"/>, the exclude settings changed: reads
    /// what it hides again, then lists every loaded folder again, in place, after the changes before
    /// it, taking out what's hidden now and showing what isn't any more. The tree isn't rebuilt: the
    /// expanded folders, the selection and the focus stay where they were. Does nothing with no folder
    /// shown, or with the patterns it has.
    /// </summary>
    /// <param name="newExcludes">The exclude settings, git patterns relative to the folder.</param>
    internal Task ApplyExcludesAsync(IReadOnlyList<string> newExcludes) {
        ArgumentNullException.ThrowIfNull(newExcludes);

        if (Workspace is null || excludes.SequenceEqual(newExcludes, StringComparer.Ordinal)) {
            return Task.CompletedTask;
        }

        excludes = [.. newExcludes];
        return RunInOrderAsync(ReloadRulesAsync);
    }

    /// <summary>Shows no folder: empties the tree, stops what was loading and stops watching.</summary>
    public void Clear() {
        Cancel();
        Workspace = null;
        Rules = null;
        RootNode = null;
        if (!Tree.IsEmpty) {
            Tree.DeleteAllItems();
        }
    }

    /// <summary>The node of <paramref name="item"/>; null for an item that isn't the explorer's.</summary>
    internal ExplorerNode? NodeOf(TreeItemId item) => Tree.GetItemData(item) as ExplorerNode;

    /// <summary>
    /// The node shown for <paramref name="path"/>, found through the loaded folders; null when the
    /// tree doesn't show it, because it's in a folder not loaded, hidden, or not there.
    /// </summary>
    internal ExplorerNode? FindNode(string path) {
        ArgumentNullException.ThrowIfNull(path);

        if (RootNode is not { } root || Workspace is not { } workspace || path.Length == 0) {
            return null;
        }

        if (IsSamePath(path, root.Path)) {
            return root;
        }

        if (!workspace.IsUnder(path, root.Path)) {
            return null;
        }

        List<string> names = [];
        for (string? current = path; current is not null && !IsSamePath(current, root.Path); current = workspace.GetParent(current)) {
            names.Add(workspace.GetName(current));
        }

        var node = root;
        for (var index = names.Count - 1; index >= 0 && node is not null; index--) {
            node = FindChild(node, names[index]);
        }

        return node;
    }

    /// <summary>
    /// Expands <paramref name="folder"/>'s item, loading its children first if they aren't loaded,
    /// and completes once it's expanded, or found empty, which is said, or its loading failed.
    /// </summary>
    internal async Task ExpandAsync(ExplorerNode folder) {
        ArgumentNullException.ThrowIfNull(folder);

        if (!folder.IsLoaded) {
            await LoadAsync(folder);
        }

        if (!folder.IsLoaded || folder.Item is not { } item || IsDisposed) {
            return;
        }

        if (folder.Children.Count == 0) {
            // Nothing expands, so the tree says nothing.
            // TRANSLATORS: {0} is a folder's name.
            announcer.Announce(_("{0} is empty.", folder.Name), AnnouncementPriority.Medium);
            return;
        }

        Tree.Expand(item);
    }

    /// <summary>
    /// What Enter, or a double click, does to <paramref name="item"/>: opens a file, and expands or
    /// collapses a folder; completes once that's done.
    /// </summary>
    internal async Task ActivateAsync(TreeItemId item) {
        if (NodeOf(item) is not { } node || Workspace is not { } workspace) {
            return;
        }

        if (!node.IsFolder) {
            if (OpenFile is { } open) {
                await open(workspace, node.Path);
            }

            return;
        }

        if (Tree.IsExpanded(item)) {
            Tree.Collapse(item);
        } else {
            await ExpandAsync(node);
        }
    }

    /// <summary>
    /// F2: starts renaming <paramref name="node"/> in place, in the tree's own field over its label,
    /// its name selected. The open folder itself isn't renamed here, which is said.
    /// </summary>
    internal void BeginRename(ExplorerNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Parent is null) {
            RefuseRoot();
            return;
        }

        if (node.Item is { } item) {
            Tree.EditLabel(item);
        }
    }

    /// <summary>
    /// Says the open folder itself can't be renamed or deleted in the explorer, for F2 or Delete on it.
    /// </summary>
    internal void RefuseRoot() =>
        announcer.Announce(_("The open folder can't be renamed or deleted here."), AnnouncementPriority.Medium);

    /// <summary>
    /// What's wrong with <paramref name="name"/> as <paramref name="node"/>'s new name, in a short
    /// sentence, or null when nothing is: one the file system refuses, or one another item of its
    /// folder has. A change of letter case alone is a name of its own.
    /// </summary>
    internal string? CheckNewName(ExplorerNode node, string name) {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(name);

        if (NameChecker.Check(name, Workspace is { } workspace && UsesWindowsNames(workspace)) is { } problem) {
            return problem;
        }

        return node.Parent is { } folder && FindChild(folder, name) is { } other && !ReferenceEquals(other, node)
            ? FailureMessages.Taken(name, folder.Name)
            : null;
    }

    /// <summary>
    /// Renames <paramref name="node"/> to <paramref name="name"/> through the workspace, then in the
    /// tree, where it takes its place among the others and stays selected if it was, and says so;
    /// the documents of its files follow (<see cref="ItemRenamed"/>). A failure other than a name that
    /// can't be taken is told (<see cref="ShowError"/>).
    /// </summary>
    /// <returns>
    /// Why the name can't be taken, to keep editing for: one the file system refuses, or one another
    /// item has, hidden ones included; null when it was renamed, or the rename failed otherwise.
    /// </returns>
    internal async Task<string?> RenameAsync(ExplorerNode node, string name) {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(name);

        if (CheckNewName(node, name) is { } problem) {
            return problem;
        }

        if (String.Equals(name, node.Name, StringComparison.Ordinal)
            || Workspace is not { } workspace
            || node.Parent is not { } folder
            || shown is not { } source) {
            return null;
        }

        var token = source.Token;
        var oldPath = node.Path;
        var oldName = node.Name;
        var newPath = workspace.Combine(folder.Path, name);
        string? taken = null;
        await RunInOrderAsync(async () => {
            movingItems++;
            try {
                await workspace.RenameAsync(oldPath, newPath, token);
            } catch (WorkspaceException error) when (error.Error == WorkspaceError.AlreadyExists) {
                taken = FailureMessages.Taken(name, folder.Name);
                return;
            } catch (WorkspaceException error) {
                logger.Warning(error, "Unable to rename {Path} to {NewPath}", oldPath, newPath);
                ShowError(FailureMessages.Rename(oldName, error.Error));
                return;
            } catch (OperationCanceledException) {
                return;
            } finally {
                movingItems--;
            }

            logger.Information("Renamed {Path} to {NewPath}", oldPath, newPath);
            if (node.Item is not null && ReferenceEquals(FindNode(oldPath), node)) {
                RenameInPlace(node, newPath, name);
            }

            ItemRenamed?.Invoke(workspace, oldPath, newPath);
            // TRANSLATORS: {0} is the old name of a file or a folder, {1} the new one.
            announcer.Announce(_("Renamed {0} to {1}.", oldName, name), AnnouncementPriority.Medium);
        });
        return taken;
    }

    /// <summary>
    /// Delete: asks "Move X to the Recycle Bin?" unless the user turned that off ("Don't ask again"
    /// turns it off), then sends <paramref name="node"/> there through the workspace, takes it out of
    /// the tree, the selection going to its neighbor, and says "Moved X to the Recycle Bin."; the
    /// documents of its files follow (<see cref="ItemDeleted"/>). The open folder itself isn't deleted
    /// here, which is said; a failure is told.
    /// </summary>
    /// <returns>Whether it went to the Recycle Bin.</returns>
    internal async Task<bool> DeleteAsync(ExplorerNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Parent is null) {
            RefuseRoot();
            return false;
        }

        if (Workspace is not { } workspace || shown is not { } source || node.Item is null) {
            return false;
        }

        // A remote workspace (Phase 5) has no bin, so it always asks, whatever the setting.
        var isLocal = workspace.Kind == WorkspaceKind.Local;
        if (settings.Current.Files.ConfirmDelete || !isLocal) {
            var (isYes, isChecked) = ConfirmDelete(node.Name);
            if (!isYes) {
                return false;
            }

            if (isChecked && isLocal) {
                var current = settings.Current;
                settings.Update(current with { Files = current.Files with { ConfirmDelete = false } });
            }
        }

        var token = source.Token;
        var path = node.Path;
        var name = node.Name;
        var isDeleted = false;
        await RunInOrderAsync(async () => {
            movingItems++;
            try {
                await workspace.DeleteAsync(path, DeleteMode.RecycleBin, token);
            } catch (WorkspaceException error) {
                logger.Warning(error, "Unable to move {Path} to the Recycle Bin", path);
                ShowError(FailureMessages.Delete(name, error.Error));
                return;
            } catch (OperationCanceledException) {
                return;
            } finally {
                movingItems--;
            }

            logger.Information("Moved {Path} to the Recycle Bin", path);
            isDeleted = true;
            if (FindNode(path) is { } gone) {
                RemoveNode(gone, sayWhy: null);
            }

            ItemDeleted?.Invoke(workspace, path);
            // TRANSLATORS: {0} is the name of a file or a folder.
            announcer.Announce(_("Moved {0} to the Recycle Bin.", name), AnnouncementPriority.Medium);
        });
        return isDeleted;
    }

    /// <summary>
    /// New File or New Folder: asks for the name (<see cref="AskName"/>), with one no item of the
    /// folder has filled in, then makes it in <paramref name="near"/>, a folder, or the folder
    /// <paramref name="near"/> is in, through the workspace, shows it there, the folder expanded, and
    /// selects it. A new file opens in a tab, which takes the focus. A failure is told.
    /// </summary>
    /// <returns>The new item's node, or null when the user canceled or it couldn't be made.</returns>
    internal async Task<ExplorerNode?> CreateAsync(ExplorerNode near, bool isFolder) {
        ArgumentNullException.ThrowIfNull(near);

        var folder = near.IsFolder ? near : near.Parent;
        if (folder is null || Workspace is not { } workspace || shown is not { } source) {
            return null;
        }

        var token = source.Token;
        // Loaded first, so the new item can be shown in it.
        if (!folder.IsLoaded) {
            await LoadAsync(folder);
            if (!folder.IsLoaded) {
                return null;
            }
        }

        HashSet<string> taken;
        try {
            // Hidden items too: a new item can't take a name one of them has.
            var entries = await workspace.ListAsync(folder.Path, token);
            taken = new HashSet<string>(entries.Select(entry => entry.Name), NameComparer(workspace));
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to list {Folder}", folder.Path);
            ShowError(ListFailureMessage(folder.Name, error.Error));
            return null;
        } catch (OperationCanceledException) {
            return null;
        }

        var isWindows = UsesWindowsNames(workspace);
        var name = AskName(
            // TRANSLATORS: The title of the dialog that asks for the name.
            isFolder ? _("New Folder") : _("New File"),
            // TRANSLATORS: The name suggested for a new file or folder: one Windows accepts. The .txt stays.
            UniqueName(isFolder ? _("New folder") : _("New file.txt"), taken),
            typed => NameChecker.Check(typed, isWindows)
                ?? (taken.Contains(typed) ? FailureMessages.Taken(typed, folder.Name) : null)
        );
        if (name is null || token.IsCancellationRequested) {
            return null;
        }

        var path = workspace.Combine(folder.Path, name);
        ExplorerNode? created = null;
        await RunInOrderAsync(async () => {
            try {
                if (isFolder) {
                    await workspace.CreateDirectoryAsync(path, token);
                } else {
                    await workspace.CreateFileAsync(path, token);
                }
            } catch (WorkspaceException error) {
                logger.Warning(error, "Unable to create {Path}", path);
                ShowError(FailureMessages.Create(name, folder.Name, error.Error));
                return;
            } catch (OperationCanceledException) {
                return;
            }

            logger.Information("Created {Path}", path);
            if (folder.Item is not null) {
                created = FindChild(folder, name) ?? InsertChild(folder, new ExplorerNode(path, name, isFolder, folder));
            }
        });

        if (created?.Item is not { } item || folder.Item is not { } folderItem) {
            return null;
        }

        // The user made it: the tree shows it, selected, in its folder.
        if (!Tree.IsExpanded(folderItem)) {
            Tree.Expand(folderItem);
        }

        Tree.SelectItem(item);
        if (!isFolder && OpenFile is { } open) {
            await open(workspace, path);
        }

        return created;
    }

    /// <summary>
    /// Copy Path or Copy Relative Path: puts <paramref name="node"/>'s full path, or its path relative
    /// to the open folder, on the clipboard, and says so.
    /// </summary>
    /// <returns>Whether it's on the clipboard.</returns>
    internal bool CopyPath(ExplorerNode node, bool isRelative) {
        ArgumentNullException.ThrowIfNull(node);

        if (Workspace is not { } workspace) {
            return false;
        }

        var text = isRelative ? workspace.GetRelativePath(node.Path) : node.Path;
        if (!SetClipboardText(text)) {
            ShowError(FailureMessages.ClipboardInUse);
            return false;
        }

        announcer.Announce(
            // TRANSLATORS: {0} is the name of a file or a folder.
            isRelative ? _("Copied the relative path of {0}.", node.Name) : _("Copied the path of {0}.", node.Name),
            AnnouncementPriority.Medium
        );
        return true;
    }

    /// <summary>Reveal in File Explorer: shows <paramref name="node"/> selected in a File Explorer window.</summary>
    /// <returns>Whether Windows showed it; when it didn't, that's told.</returns>
    internal bool Reveal(ExplorerNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (RevealInFileExplorer(node.Path)) {
            return true;
        }

        logger.Warning("Windows couldn't show {Path} in File Explorer", node.Path);
        // TRANSLATORS: {0} is the name of a file or a folder. Use the name Windows gives File Explorer.
        ShowError(_("Windows couldn't show {0} in File Explorer.", node.Name));
        return false;
    }

    /// <summary>
    /// Applies a batch of changes on disk to the tree, after the changes before it, and completes once
    /// it's applied; the watch's batches come here, and tests give their own.
    /// </summary>
    internal Task ApplyChangesAsync(IReadOnlyList<WorkspaceChange> changes) {
        ArgumentNullException.ThrowIfNull(changes);

        return RunInOrderAsync(() => ApplyAsync(changes));
    }

    /// <summary>What the user hears when the folder named <paramref name="name"/> couldn't be listed.</summary>
    internal static string ListFailureMessage(string name, WorkspaceError error) => error switch {
        // TRANSLATORS: {0} is the name of a file or a folder.
        WorkspaceError.NotFound => _("{0} isn't there anymore.", name),
        // TRANSLATORS: {0} is a folder's name.
        WorkspaceError.AccessDenied => _("You don't have permission to open {0}.", name),
        WorkspaceError.InUse => FailureMessages.InUse(name),
        // TRANSLATORS: {0} is a folder's name.
        _ => _("Stilion couldn't open {0}.", name),
    };

    /// <summary>
    /// <paramref name="name"/>, or, when <paramref name="taken"/> has it, the first of "name (2)",
    /// "name (3)" and on that it doesn't, the number before the extension, as Windows Explorer names
    /// a second new folder.
    /// </summary>
    internal static string UniqueName(string name, IReadOnlySet<string> taken) {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(taken);

        if (!taken.Contains(name)) {
            return name;
        }

        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length];
        for (var number = 2; ; number++) {
            var numbered = $"{stem} ({number}){extension}";
            if (!taken.Contains(numbered)) {
                return numbered;
            }
        }
    }

    /// <summary>
    /// Before a folder expands: one whose children aren't loaded doesn't expand yet; its children
    /// load, then it expands, its children there.
    /// </summary>
    private async void OnItemExpanding(object? sender, TreeEventArgs e) {
        if (e.Item is not { } item || NodeOf(item) is not { IsFolder: true, IsLoaded: false } folder) {
            return;
        }

        // Before anything is awaited: the tree reads the veto as the handler returns.
        e.Cancel = true;
        await ExpandAsync(folder);
    }

    /// <summary>F2 renames the selected item; Delete sends it to the Recycle Bin.</summary>
    private async void OnItemKeyDown(object? sender, TreeEventArgs e) {
        if (SelectedNode is not { } node) {
            e.Skip();
            return;
        }

        switch (e.KeyCode) {
            case KeyCode.F2:
                BeginRename(node);
                break;
            case KeyCode.Delete:
                await DeleteAsync(node);
                break;
            default:
                e.Skip();
                break;
        }
    }

    /// <summary>
    /// The open folder itself isn't renamed in the explorer. Any other item's rename field is named
    /// "Rename X" for screen readers, before it takes the focus.
    /// </summary>
    private void OnLabelEditStarting(object? sender, TreeEventArgs e) {
        if (e.Item is not { } item || NodeOf(item) is not { Parent: not null } node) {
            e.Cancel = true;
            RefuseRoot();
            return;
        }

        // The tree made its field before asking, and focuses it once the handler returns; WxKit wraps
        // it only then (wxWidgets/wxWidgets#27580).
        var field = InteropMethods.SendMessage(Tree.NativeHandle, TreeView.GetEditControl, 0, 0);
        if (field == 0) {
            return;
        }

        // A file's name, in a tree laid out right to left too.
        TextDirection.ReadLeftToRight(field);
        try {
            // It goes with the field, whose destruction clears the name.
            // TRANSLATORS: What a screen reader calls the field where a new name is typed; {0} is the name now.
            AccessibleNamer.SetName(field, _("Rename {0}", node.Name));
        } catch (InvalidOperationException error) {
            logger.Warning(error, "Unable to name the rename field of {Path}", node.Path);
        }
    }

    /// <summary>
    /// Before a paste into the rename field: says so when another program has the clipboard. It's announced, never
    /// shown in a message box, which would take the focus and so end the rename.
    /// </summary>
    private void OnPasting(object? sender, CommandEventArgs e) {
        if (SystemClipboard.WaitUntilFree(this)) {
            e.Skip();
        } else {
            announcer.Announce(FailureMessages.ClipboardInUse, AnnouncementPriority.High);
        }
    }

    /// <summary>
    /// When the rename field closes: Escape changes nothing; a name that can't be taken says why and
    /// opens the field again, the name typed in it; any other name renames the item. The tree never
    /// takes the name itself: the label changes once the item is renamed on disk.
    /// </summary>
    private async void OnLabelEditEnding(object? sender, TreeEventArgs e) {
        // Before anything is awaited: the tree reads the veto as the handler returns.
        e.Cancel = true;
        if (e.IsEditCanceled || e.Label is not { } name || e.Item is not { } item || NodeOf(item) is not { } node) {
            return;
        }

        var problem = CheckNewName(node, name);
        // Once the field is gone: the tree opens no other while it closes one.
        await Task.Yield();
        problem ??= await RenameAsync(node, name);
        if (problem is not null && !IsDisposed && node.Item is { } shownItem) {
            Tree.EditLabel(shownItem);
            if (Tree.EditControl is { } field) {
                field.ChangeValue(name);
                field.SelectAll();
            }

            announcer.Announce(problem, AnnouncementPriority.High);
        }
    }

    /// <summary>
    /// Loads <paramref name="folder"/>'s children, unless they're loading already: lists the folder,
    /// leaves out what the rules hide, and appends the rest in order. A folder left empty shows no
    /// button. One that couldn't be listed says why, and stays unloaded, so
    /// expanding it tries again.
    /// </summary>
    private Task LoadAsync(ExplorerNode folder) {
        if (folder.Loading is { } running) {
            return running;
        }

        var loading = LoadChildrenAsync(folder);
        // One that finished at once has nothing to wait for, and cleared Loading already.
        if (!loading.IsCompleted) {
            folder.Loading = loading;
        }

        return loading;
    }

    private async Task LoadChildrenAsync(ExplorerNode folder) {
        if (Workspace is not { } workspace || Rules is not { } rules || shown is not { } source) {
            return;
        }

        try {
            var token = source.Token;
            var entries = await workspace.ListAsync(folder.Path, token);
            var visible = await rules.FilterAsync(folder.Path, entries, token);
            if (token.IsCancellationRequested || IsDisposed || folder.Item is not { } item) {
                return;
            }

            List<ExplorerNode> children = [
                .. visible.Select(entry => new ExplorerNode(entry.Path, entry.Name, IgnoreRules.IsFolder(entry.Kind), folder)),
            ];
            children.Sort(ExplorerNode.Compare);
            foreach (var child in children) {
                child.Item = Tree.AppendItem(item, child.Name, data: child);
                if (child.IsFolder) {
                    Tree.SetItemHasChildren(child.Item.Value);
                }
            }

            folder.Children.AddRange(children);
            folder.IsLoaded = true;
            if (children.Count == 0) {
                Tree.SetItemHasChildren(item, false);
            }
        } catch (OperationCanceledException) {
            // Another folder was shown, or the window closed.
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to list {Folder}", folder.Path);
            announcer.Announce(ListFailureMessage(folder.Name, error.Error), AnnouncementPriority.High);
        } finally {
            folder.Loading = null;
        }
    }

    /// <summary>Starts watching the shown folder; a watch that can't start is logged, and the tree then follows nothing.</summary>
    private void StartWatching(IWorkspace workspace) {
        try {
            var started = workspace.Watch(workspace.Root, includeSubfolders: true);
            started.Changed += OnWatchChanged;
            watch = started;
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to watch {Folder}; the explorer won't follow changes on disk", workspace.Root);
        }
    }

    /// <summary>A batch of changes on disk, on a thread pool thread: applied on the GUI thread, after those before it.</summary>
    private void OnWatchChanged(object? sender, WorkspaceChangesEventArgs e) {
        var changes = e.Changes;
        // Not posted when the application is exiting, and nothing is shown any more.
        Application.TryPost(async () => {
            // The folder shown may have changed, or the window closed, since the batch was raised.
            if (!IsDisposed && sender is not null && ReferenceEquals(sender, watch)) {
                if (Workspace is { } workspace) {
                    ChangesOnDisk?.Invoke(workspace, changes);
                }

                await ApplyChangesAsync(changes);
            }
        });
    }

    /// <summary>Applies <paramref name="changes"/> to the tree, one after the other.</summary>
    private async Task ApplyAsync(IReadOnlyList<WorkspaceChange> changes) {
        if (shown is not { } source || Workspace is null) {
            return;
        }

        var token = source.Token;
        try {
            foreach (var change in changes) {
                if (token.IsCancellationRequested || IsDisposed) {
                    return;
                }

                switch (change.Kind) {
                    case WorkspaceChangeKind.Rescan:
                        if (RootNode is { } root) {
                            await ReloadAsync(root, token);
                        }

                        break;
                    case WorkspaceChangeKind.Deleted:
                        if (FindNode(change.Path) is { Parent: not null } deleted) {
                            // TRANSLATORS: {0} is the name of a file or a folder.
                            RemoveNode(deleted, _("{0} was deleted.", deleted.Name));
                        }

                        break;
                    case WorkspaceChangeKind.Created:
                    case WorkspaceChangeKind.Changed:
                        if (FindNode(change.Path) is null) {
                            await AddPathAsync(change.Path, token);
                        }

                        break;
                    case WorkspaceChangeKind.Renamed when change.OldPath is { } oldPath:
                        await MoveAsync(oldPath, change.Path, token);
                        break;
                }
            }
        } catch (OperationCanceledException) {
            // Another folder was shown, or the window closed.
        }
    }

    /// <summary>
    /// Shows the item at <paramref name="path"/> in its folder, in order, when the folder is loaded,
    /// the item is there, and the rules don't hide it; in a folder not loaded, it does nothing.
    /// </summary>
    private async Task AddPathAsync(string path, CancellationToken token) {
        if (Workspace is not { } workspace
            || Rules is not { } rules
            || workspace.GetParent(path) is not { } folderPath
            || FindNode(folderPath) is not { IsFolder: true } folder) {
            return;
        }

        if (folder.Loading is { } loading) {
            await loading;
        }

        if (!folder.IsLoaded) {
            return;
        }

        WorkspaceFileInfo? info;
        try {
            info = await workspace.GetInfoAsync(path, token);
        } catch (WorkspaceException error) {
            logger.Debug(error, "Unable to read {Path} to show it", path);
            return;
        }

        if (info is null) {
            // Gone again.
            return;
        }

        var name = workspace.GetName(path);
        WorkspaceEntry entry = new(name, path, info.Kind, info.Size, info.LastWriteTime);
        var visible = await rules.FilterAsync(folder.Path, [entry], token);
        // Shown meanwhile, or its folder taken away.
        if (visible.Count == 0 || folder.Item is null || FindChild(folder, name) is not null) {
            return;
        }

        InsertChild(folder, new ExplorerNode(path, name, IgnoreRules.IsFolder(info.Kind), folder));
    }

    /// <summary>
    /// After a rename on disk: the item renamed in its folder keeps its place in the tree, its loaded
    /// children and its expansion, and takes its new name and its place among the others; one moved to
    /// another folder, or hidden by its new name, leaves the tree and shows in its new folder if that's
    /// loaded. An item at the new path is replaced. A selected item renamed is said; one taken away
    /// moves the selection to its neighbor, which is said.
    /// </summary>
    private async Task MoveAsync(string oldPath, string newPath, CancellationToken token) {
        if (Workspace is not { } workspace || Rules is not { } rules) {
            return;
        }

        if (FindNode(oldPath) is not { Parent: { } folder } node) {
            await AddPathAsync(newPath, token);
            return;
        }

        var newName = workspace.GetName(newPath);
        var isSameFolder = workspace.GetParent(newPath) is { } newFolder && IsSamePath(newFolder, folder.Path);
        if (isSameFolder) {
            WorkspaceEntry entry = new(
                newName,
                newPath,
                node.IsFolder ? WorkspaceEntryKind.Folder : WorkspaceEntryKind.File,
                0,
                default
            );
            var visible = await rules.FilterAsync(folder.Path, [entry], token);
            if (node.Item is null) {
                return;
            }

            if (visible.Count > 0) {
                if (FindChild(folder, newName) is { } replaced && !ReferenceEquals(replaced, node)) {
                    // TRANSLATORS: {0} is the name of a file or a folder.
                    RemoveNode(replaced, _("{0} was replaced.", replaced.Name));
                }

                var oldName = node.Name;
                var isSelected = ReferenceEquals(SelectedNode, node);
                RenameInPlace(node, newPath, newName);
                if (isSelected && IsTreeFocused) {
                    // TRANSLATORS: {0} is the old name of a file or a folder, {1} the new one.
                    announcer.Announce(_("{0} was renamed to {1}.", oldName, newName), AnnouncementPriority.Medium);
                }

                return;
            }
        }

        // TRANSLATORS: {0} is the name of a file or a folder.
        RemoveNode(node, _("{0} was moved or renamed.", node.Name));
        await AddPathAsync(newPath, token);
    }

    /// <summary>
    /// Reads what the folder shown hides with <see cref="excludes"/>, then lists every loaded folder
    /// again with it; a failure is logged, and the tree stays as it was.
    /// </summary>
    private async Task ReloadRulesAsync() {
        if (shown is not { } source || Workspace is not { } workspace || RootNode is not { } root) {
            return;
        }

        var token = source.Token;
        try {
            var rules = await IgnoreRules.LoadAsync(workspace, excludes, token);
            if (token.IsCancellationRequested || IsDisposed) {
                return;
            }

            Rules = rules;
            await ReloadAsync(root, token, isHiding: true);
        } catch (OperationCanceledException) {
            // Another folder was shown, or the window closed.
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to read what {Folder} hides again", workspace.Root);
        }
    }

    /// <summary>
    /// After a rescan: lists every loaded folder again, from <paramref name="folder"/> down, and takes
    /// out of the tree what isn't there any more and shows what's new, in place, every other item
    /// left as it is. A folder that isn't there any more leaves the tree. With
    /// <paramref name="isHiding"/>, the rules changed, and what leaves the tree is said to be hidden
    /// rather than deleted.
    /// </summary>
    private async Task ReloadAsync(ExplorerNode folder, CancellationToken token, bool isHiding = false) {
        if (Workspace is not { } workspace || Rules is not { } rules || !folder.IsLoaded || folder.Item is null) {
            return;
        }

        IReadOnlyList<WorkspaceEntry> visible;
        try {
            var entries = await workspace.ListAsync(folder.Path, token);
            visible = await rules.FilterAsync(folder.Path, entries, token);
        } catch (WorkspaceException error) when (error.Error == WorkspaceError.NotFound && folder.Parent is not null) {
            if (folder.Item is not null) {
                RemoveNode(folder, _("{0} was deleted.", folder.Name));
            }

            return;
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to list {Folder} again", folder.Path);
            return;
        }

        if (folder.Item is null) {
            return;
        }

        var comparer = NameComparer(workspace);
        Dictionary<string, WorkspaceEntry> byName = new(comparer);
        foreach (var entry in visible) {
            byName[entry.Name] = entry;
        }

        foreach (var child in folder.Children.ToList()) {
            if (!byName.TryGetValue(child.Name, out var entry) || IgnoreRules.IsFolder(entry.Kind) != child.IsFolder) {
                RemoveNode(
                    child,
                    isHiding
                        // TRANSLATORS: {0} is the name of a file or a folder that the settings or .gitignore hide now.
                        ? _("{0} is hidden now.", child.Name)
                        : _("{0} was deleted.", child.Name)
                );
            } else if (!String.Equals(entry.Name, child.Name, StringComparison.Ordinal)) {
                // Its letter case changed.
                RenameInPlace(child, entry.Path, entry.Name);
            }
        }

        foreach (var entry in visible) {
            if (FindChild(folder, entry.Name) is null) {
                InsertChild(folder, new ExplorerNode(entry.Path, entry.Name, IgnoreRules.IsFolder(entry.Kind), folder));
            }
        }

        foreach (var child in folder.Children.Where(child => child.IsLoaded).ToList()) {
            await ReloadAsync(child, token, isHiding);
        }
    }

    /// <summary>
    /// Shows <paramref name="node"/> among <paramref name="folder"/>'s children, in its order, and
    /// gives the folder its button if it had none. The selection and the focus stay where they are.
    /// </summary>
    private ExplorerNode InsertChild(ExplorerNode folder, ExplorerNode node) {
        var index = folder.Children.FindIndex(child => ExplorerNode.Compare(node, child) < 0);
        if (index < 0) {
            index = folder.Children.Count;
        }

        var folderItem = folder.Item ?? throw new InvalidOperationException("The folder isn't in the tree.");
        node.Item = Tree.InsertItem(folderItem, index, node.Name, data: node);
        if (node.IsFolder) {
            Tree.SetItemHasChildren(node.Item.Value);
        }

        folder.Children.Insert(index, node);
        if (folder.Children.Count == 1) {
            Tree.SetItemHasChildren(folderItem);
        }

        return node;
    }

    /// <summary>
    /// Gives <paramref name="node"/>, and its loaded children's paths, its new name and path, and
    /// moves its item to its place among its folder's, keeping its children, its expansion and the
    /// selection.
    /// </summary>
    private void RenameInPlace(ExplorerNode node, string path, string name) {
        if (Workspace is not { } workspace || node.Item is not { } item) {
            return;
        }

        node.Rename(path, name, workspace.Combine);
        Tree.SetItemText(item, name);
        if (node.Parent is { Item: { } folderItem } folder) {
            folder.Children.Sort(ExplorerNode.Compare);
            Tree.SortChildren(folderItem);
        }
    }

    /// <summary>
    /// Takes <paramref name="node"/>, and its children, out of the tree. When the selection is in it,
    /// it goes first to the node's next item in its folder, or its previous, or its folder, and with
    /// <paramref name="sayWhy"/> given, and the tree focused, that's said: "X was deleted. Y is selected."
    /// </summary>
    private void RemoveNode(ExplorerNode node, string? sayWhy) {
        if (node.Parent is not { } folder || node.Item is not { } item) {
            return;
        }

        ExplorerNode? selected = null;
        if (node.Contains(SelectedNode)) {
            var index = folder.Children.IndexOf(node);
            selected = index + 1 < folder.Children.Count ? folder.Children[index + 1]
                : index > 0 ? folder.Children[index - 1]
                : folder;
            if (selected.Item is { } neighbor) {
                Tree.SelectItem(neighbor);
            }
        }

        Forget(node);
        Tree.DeleteItem(item);
        folder.Children.Remove(node);
        if (folder.Children.Count == 0 && folder.Item is { } folderItem) {
            Tree.SetItemHasChildren(folderItem, false);
        }

        if (selected is not null && sayWhy is not null && IsTreeFocused) {
            announcer.Announce(
                // TRANSLATORS: {0} is a sentence that says what happened to an item, such as "notes.txt was deleted.",
                // {1} the name of the item selected now.
                _("{0} {1} is selected.", sayWhy, selected.Name),
                AnnouncementPriority.Medium
            );
        }
    }

    /// <summary>Whether the tree has the focus, not counting its rename field.</summary>
    private bool IsTreeFocused => ReferenceEquals(FindFocus(), Tree);

    /// <summary>Clears the items of <paramref name="node"/> and its children, which leave the tree, so work still running finds them gone.</summary>
    private static void Forget(ExplorerNode node) {
        node.Item = null;
        foreach (var child in node.Children) {
            Forget(child);
        }
    }

    /// <summary>
    /// The loaded child of <paramref name="folder"/> named <paramref name="name"/>, compared as the
    /// workspace's file system compares names; null when it has none.
    /// </summary>
    private ExplorerNode? FindChild(ExplorerNode folder, string name) {
        var comparer = Workspace is { } workspace ? NameComparer(workspace) : StringComparer.Ordinal;
        return folder.Children.FirstOrDefault(child => comparer.Equals(child.Name, name));
    }

    /// <summary>Whether two paths of the workspace name the same item.</summary>
    private bool IsSamePath(string first, string second) =>
        (Workspace is { } workspace ? NameComparer(workspace) : StringComparer.Ordinal).Equals(first, second);

    /// <summary>
    /// Runs <paramref name="work"/> once the changes and operations started before it are done, and
    /// completes once it's done.
    /// </summary>
    private Task RunInOrderAsync(Func<Task> work) => applying.Run(work);

    /// <summary>Whether Windows' rules for names apply in <paramref name="workspace"/>: a local one on Windows.</summary>
    private static bool UsesWindowsNames(IWorkspace workspace) =>
        workspace.Kind == WorkspaceKind.Local && OperatingSystem.IsWindows();

    /// <summary>How <paramref name="workspace"/>'s file system compares names and paths (<see cref="IWorkspace.PathComparison"/>).</summary>
    private static StringComparer NameComparer(IWorkspace workspace) =>
        StringComparer.FromComparison(workspace.PathComparison);

    /// <summary>Opens a File Explorer window with <paramref name="path"/> selected in its folder.</summary>
    private static bool ShowInFileExplorer(string path) {
        try {
            // A path on Windows holds no quotation mark.
            using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") {
                UseShellExecute = false,
            });
            return process is not null;
        } catch (Win32Exception) {
            return false;
        }
    }

    private void Cancel() {
        if (watch is { } watching) {
            watch = null;
            watching.Changed -= OnWatchChanged;
            watching.Dispose();
        }

        if (shown is { } source) {
            shown = null;
            source.Cancel();
            source.Dispose();
        }
    }
}
