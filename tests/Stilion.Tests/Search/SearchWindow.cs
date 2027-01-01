using Oire.Stilion.Search;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using WxKit;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// A main window, shown in the background, whose search page searches a <see cref="SearchedWorkspace"/>, for a test
/// that gives the results.
/// </summary>
/// <remarks>
/// Nothing happens as time passes, however slow the computer is: the test says when the user has stopped typing
/// (<see cref="Typing"/>), and the number of results so far is shown only when it asks (<see cref="SearchProgress.Show"/>).
/// </remarks>
internal sealed class SearchWindow {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(900, 650);

    private SearchWindow(SettingsService? settings, string? folder) {
        Workspace = new SearchedWorkspace(folder ?? @"C:\project");
        Window = MainWindowBuilder.Build(Announcer, settings: settings);
        Window.Notifications.IsAppActive = static () => true;
        Window.Search.FindWorkspace = () => Workspace;
        Window.Search.TypingTimer = Typing;
        Window.Search.Progress.Timer = new ManualDelayTimer();
    }

    public CapturingAnnouncer Announcer { get; } = new();

    public MainWindow Window { get; }

    /// <summary>The pause after which a search starts by itself: over once the test fires it.</summary>
    public ManualDelayTimer Typing { get; } = new();

    public SearchedWorkspace Workspace { get; }

    public SearchPane Pane => Window.SearchPane;

    public SearchController Controller => Window.Search;

    /// <summary>The page's tree, once it's built.</summary>
    public TreeCtrl Tree => Pane.Tree!;

    /// <summary>The texts of the files in the tree, in its order.</summary>
    public IReadOnlyList<string> FileTexts => Tree.RootItem is { } root ? [.. Tree.GetChildren(root).Select(Tree.GetItemText)] : [];

    /// <summary>What the line above the results says; empty while it's hidden.</summary>
    public string Status => Pane.Status is { IsShown: true } status ? status.Label : String.Empty;

    /// <summary>What is said beside the field for what to search for; empty while it's hidden.</summary>
    public string Problem => Pane.Problem is { IsShown: true } problem ? problem.Label : String.Empty;

    /// <summary>Runs <paramref name="body"/> with the window, the focus in its editor, and destroys it.</summary>
    /// <param name="body">The test.</param>
    /// <param name="settings">The settings; the defaults when null.</param>
    /// <param name="folder">The folder searched, whose files open; one that isn't there when null.</param>
    public static Task Run(Func<SearchWindow, Task> body, SettingsService? settings = null, string? folder = null) => Gui.Run(async () => {
        SearchWindow search = new(settings, folder);
        try {
            search.Window.Size = search.Window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(search.Window);
            await Gui.WaitUntil(() => WxKit.Window.FindFocus() == search.Window.Editor);
            search.Announcer.Clear();
            await body(search);
        } finally {
            if (!search.Window.IsDisposed) {
                search.Window.Destroy();
                // Its watch on the folder of a file it opened goes with it.
                await Gui.WaitUntil(() => search.Window.IsDisposed);
            }
        }
    });

    /// <summary>Shows the page with <paramref name="text"/> to search for, the focus in its field.</summary>
    public void Open(string text = "red") {
        Window.Commands.Run(CommandId.Search);
        Pane.QueryField!.ChangeValue(text);
    }

    /// <summary>Presses Enter as the window's CharHook gives it, and waits until the workspace is asked.</summary>
    /// <returns>The search it started.</returns>
    public async Task<SearchRun> PressEnter() {
        var before = Workspace.Runs.Count;
        Window.HandleKey(KeyCode.Return, KeyModifiers.None);
        await Gui.WaitUntil(() => Workspace.Runs.Count > before);
        return Workspace.Runs[^1];
    }

    /// <summary>The item of <paramref name="node"/> in the tree, made now if the tree doesn't have it yet.</summary>
    public TreeItemId ItemOf(SearchResultNode node) => Pane.Results.GetItem(node);

    /// <summary>Waits until <paramref name="count"/> files are in the tree.</summary>
    public Task WaitForFiles(int count) => Gui.WaitUntil(() => FileTexts.Count == count);

    /// <summary>Waits until no search is under way.</summary>
    public Task WaitForEnd() => Gui.WaitUntil(() => !Controller.IsRunning);
}
