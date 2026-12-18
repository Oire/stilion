using Oire.Punctum.Engine.Ignoring;
using Oire.Punctum.Engine.Workspaces;
using Serilog;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui.Panes;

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
/// editor; on a folder, it expands or collapses it. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class ExplorerPane: Panel {
    private readonly IAnnouncer announcer;
    private readonly ILogger logger = Log.ForContext<ExplorerPane>();
    private CancellationTokenSource? shown;

    /// <summary>Creates the explorer in <paramref name="parent"/>, with no folder shown.</summary>
    /// <param name="parent">The window it's in.</param>
    /// <param name="announcer">Says what the tree itself doesn't: an empty folder, a folder that couldn't be read.</param>
    public ExplorerPane(Window parent, IAnnouncer announcer) : base(parent) {
        ArgumentNullException.ThrowIfNull(announcer);

        this.announcer = announcer;
        // The label first: a control takes its accessible name from the StaticText just before it.
        Heading = new StaticText(this, Title);
        Tree = new TreeCtrl(this, style: TreeCtrlStyle.HasButtons | TreeCtrlStyle.LinesAtRoot);
        Tree.SetAccessibleName(Title);

        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(Heading, new SizerFlags().Border(Direction.All, FromDip(4)));
        sizer.Add(Tree, new SizerFlags(1).Expand());
        Sizer = sizer;

        Tree.ItemExpanding += OnItemExpanding;
        Tree.ItemActivated += async (_, e) => {
            if (e.Item is { } item) {
                await ActivateAsync(item);
            }
        };
        Disposed += (_, _) => Cancel();
    }

    /// <summary>What the label says, and the tree's accessible name.</summary>
    internal static string Title => _("Explorer");

    /// <summary>The label before the tree, which says "Explorer".</summary>
    internal StaticText Heading { get; }

    /// <summary>The tree of the folder's files and folders.</summary>
    internal TreeCtrl Tree { get; }

    /// <summary>The workspace shown; null when no folder is.</summary>
    internal IWorkspace? Workspace { get; private set; }

    /// <summary>What the tree hides; null when no folder is shown.</summary>
    internal IgnoreRules? Rules { get; private set; }

    /// <summary>The folder's node, the tree's root; null when no folder is shown.</summary>
    internal ExplorerNode? RootNode { get; private set; }

    /// <summary>
    /// Opens a file of the workspace, from Enter or a double click on it; the window sets it to open
    /// the file in a tab and give its editor the focus.
    /// </summary>
    internal Func<IWorkspace, string, Task>? OpenFile { get; set; }

    /// <summary>
    /// Shows <paramref name="workspace"/>'s folder, in place of what was shown: reads what it hides,
    /// with <paramref name="excludes"/>, then makes the folder the root and expands it, which loads
    /// its files and folders, and selects it. The focus stays where it is.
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
        // Windows' file systems ignore letter case, and git there too (core.ignoreCase).
        var rules = await IgnoreRules.LoadAsync(
            workspace,
            excludes,
            ignoreCase: workspace.Kind == WorkspaceKind.Local && OperatingSystem.IsWindows(),
            source.Token
        );
        if (source.IsCancellationRequested || IsDisposed) {
            return;
        }

        Rules = rules;
        ExplorerNode root = new(workspace.Root, workspace.DisplayName, isFolder: true, parent: null);
        root.Item = Tree.AddRoot(root.Name, data: root);
        Tree.SetItemHasChildren(root.Item.Value);
        RootNode = root;
        Tree.SelectItem(root.Item.Value);
        await ExpandAsync(root);
    }

    /// <summary>Shows no folder: empties the tree and stops what was loading.</summary>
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
    /// Before a folder expands: one whose children aren't loaded doesn't expand yet; its children
    /// load, then it expands, its children there.
    /// </summary>
    private async void OnItemExpanding(object? sender, TreeEventArgs e) {
        if (e.Item is not { } item || NodeOf(item) is not { IsFolder: true, IsLoaded: false } folder) {
            return;
        }

        // Before anything is awaited: the tree reads the veto as the handler returns.
        e.Veto();
        await ExpandAsync(folder);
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

    /// <summary>What the user hears when the folder named <paramref name="name"/> couldn't be listed.</summary>
    internal static string ListFailureMessage(string name, WorkspaceError error) => error switch {
        WorkspaceError.NotFound => _("{0} isn't there anymore.", name),
        WorkspaceError.AccessDenied => _("You don't have permission to open {0}.", name),
        _ => _("Punctum couldn't open {0}.", name),
    };

    private void Cancel() {
        if (shown is { } source) {
            shown = null;
            source.Cancel();
            source.Dispose();
        }
    }
}
