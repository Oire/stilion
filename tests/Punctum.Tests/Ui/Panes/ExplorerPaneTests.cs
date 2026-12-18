using AwesomeAssertions;
using Oire.Punctum.Engine.Workspaces;
using Oire.Punctum.Services.Configuration;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Ui.Commands;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Ui.Panes;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Tests.Ui.Panes;

/// <summary>
/// The explorer: a folder opened from File, Open Folder shown as a tree, folders first then files by
/// name, loaded only as folders expand, without what <c>.gitignore</c> and the exclude settings hide;
/// Enter opens a file or toggles a folder; the tree's MSAA role, name, items and their states; one
/// folder per window, New Window, and Open Recent.
/// </summary>
/// <remarks>
/// The folders are under the temporary folder, outside any git repository, so no <c>.gitignore</c>
/// above them counts. The windows are shown in the background, never activated.
/// </remarks>
public sealed class ExplorerPaneTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>A folder of this test class's own, holding the folders it opens.</summary>
    private readonly string top = Path.Combine(
        Path.GetTempPath(),
        "Punctum.Tests",
        nameof(ExplorerPaneTests),
        Guid.NewGuid().ToString("N")
    );

    /// <summary>The folder most tests open: a repository with folders, files and what it ignores.</summary>
    private readonly string project;

    public ExplorerPaneTests() {
        project = Path.Combine(top, "project");
        Directory.CreateDirectory(Path.Combine(project, ".git"));
        Write(".gitignore", "*.log\nbuild/\n");
        Write("build/out.txt");
        Write("src/main.cs", "class Main {}\n");
        Write("src/util.cs");
        Write("src/generated.g.cs");
        Write("src/.gitignore", "*.g.cs\n");
        Write("src/Sub/deep.txt");
        Write("Docs/readme.md");
        Directory.CreateDirectory(Path.Combine(project, "empty"));
        Write("file10.txt");
        Write("file2.txt");
        Write("B.txt");
        Write("a.txt");
        Write("debug.log");
        Write("Thumbs.db");
    }

    public void Dispose() {
        if (Directory.Exists(top)) {
            Directory.Delete(top, recursive: true);
        }
    }

    /// <summary>Writes <paramref name="text"/> to <paramref name="relative"/> in the project, making its folders.</summary>
    private void Write(string relative, string text = "") {
        var path = Path.Combine(project, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>
    /// Shows a main window at a fixed size in the background, runs <paramref name="body"/>, and
    /// destroys the window, and any window it opened.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, CapturingAnnouncer, Task> body) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        List<MainWindow> opened = [];
        window.ShowNewWindow = another => {
            opened.Add(another);
            another.Size = another.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(another);
        };
        window.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            await body(window, announcer);
        } finally {
            foreach (var another in opened.Where(another => !another.IsDisposed)) {
                another.Destroy();
            }

            window.Destroy();
        }
    });

    /// <summary>The texts of <paramref name="folder"/>'s children in the tree, in its order.</summary>
    private static List<string> ChildTexts(ExplorerPane pane, ExplorerNode folder) =>
        [.. folder.Children.Select(child => pane.Tree.GetItemText(child.Item!.Value))];

    /// <summary>The loaded child of <paramref name="folder"/> named <paramref name="name"/>.</summary>
    private static ExplorerNode Child(ExplorerNode folder, string name) =>
        folder.Children.Single(child => child.Name == name);

    [Fact]
    public Task ShowsTheFolderAsItsRootWithFoldersFirstThenFilesByName() => WithWindow(async (window, _) => {
        (await window.OpenFolderAsync(project)).Should().BeTrue();

        var pane = window.Explorer;
        var root = pane.RootNode!;
        pane.IsShown.Should().BeTrue();
        pane.Tree.GetItemText(root.Item!.Value).Should().Be("project");
        pane.Tree.IsExpanded(root.Item.Value).Should().BeTrue("the folder opens expanded");
        ChildTexts(pane, root).Should().Equal(
            "Docs", "empty", "src", ".gitignore", "a.txt", "B.txt", "file2.txt", "file10.txt"
        );
        pane.Tree.ItemHasChildren(Child(root, "src").Item!.Value).Should().BeTrue("a folder shows it can expand");
        pane.Tree.ItemHasChildren(Child(root, "a.txt").Item!.Value).Should().BeFalse();
    });

    [Fact]
    public void SortsFoldersFirstThenNamesIgnoringCaseWithNumbersAsNumbers() {
        ExplorerNode Node(string name, bool isFolder) => new(Path.Combine(project, name), name, isFolder, parent: null);
        List<ExplorerNode> nodes = [
            Node("file10.txt", false), Node("Zeta", true), Node("b.txt", false), Node("File2.txt", false),
            Node("alpha", true), Node("A.txt", false),
        ];

        nodes.Sort(ExplorerNode.Compare);

        nodes.Select(node => node.Name).Should().Equal("alpha", "Zeta", "A.txt", "b.txt", "File2.txt", "file10.txt");
    }

    [Fact]
    public Task HidesWhatGitIgnoreAndTheExcludeSettingsHide() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;

        var names = root.Children.Select(child => child.Name).ToList();
        names.Should().NotContain(["debug.log", "build", ".git", "Thumbs.db"]);

        var src = Child(root, "src");
        await pane.ExpandAsync(src);
        src.Children.Select(child => child.Name).Should().Equal("Sub", ".gitignore", "main.cs", "util.cs");
    });

    [Fact]
    public Task LoadsAFolderOnlyWhenItsExpanded() => WithWindow(async (window, _) => {
        ListingWorkspace workspace = new(project);
        var pane = window.Explorer;
        pane.Show();
        window.Layout();

        await pane.ShowFolderAsync(workspace, FilesSettings.DefaultExcludes);

        workspace.Listed.Should().Equal([workspace.Root], "only the folder, expanded as it opens, is listed");
        var src = Child(pane.RootNode!, "src");
        src.IsLoaded.Should().BeFalse();

        // Expanding the item the tree's way: the tree asks first, the folder loads, then it expands.
        pane.Tree.Expand(src.Item!.Value);
        await Gui.WaitUntil(() => pane.Tree.IsExpanded(src.Item.Value));

        workspace.Listed.Should().Equal(workspace.Root, src.Path);
        Child(src, "Sub").IsLoaded.Should().BeFalse("a folder inside isn't loaded until it's expanded too");
    });

    [Fact]
    public Task ExpandingWithTheRightArrowKeepsTheSelectionAndTheFocus() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var src = Child(pane.RootNode!, "src");
        pane.Tree.SelectItem(src.Item!.Value);
        pane.Tree.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == pane.Tree);

        await KeyPresser.Post(pane.Tree.NativeHandle, KeyPresser.Right, () => pane.Tree.IsExpanded(src.Item.Value));

        pane.Tree.Selection.Should().Be(src.Item.Value, "expanding moves no selection");
        Window.FindFocus().Should().BeSameAs(pane.Tree);
        ChildTexts(pane, src).Should().Equal("Sub", ".gitignore", "main.cs", "util.cs");
        announcer.Messages.Should().BeEmpty("loading says nothing");
    });

    [Fact]
    public Task SaysAFolderIsEmptyWhenItsExpanded() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var empty = Child(pane.RootNode!, "empty");

        await pane.ExpandAsync(empty);

        empty.IsLoaded.Should().BeTrue();
        pane.Tree.ItemHasChildren(empty.Item!.Value).Should().BeFalse("an empty folder shows no button");
        announcer.Messages.Should().Equal("empty is empty.");
    });

    [Fact]
    public Task SaysWhyAFolderCouldntBeListedAndTriesAgain() => WithWindow(async (window, announcer) => {
        ListingWorkspace workspace = new(project);
        var pane = window.Explorer;
        await pane.ShowFolderAsync(workspace, FilesSettings.DefaultExcludes);
        var src = Child(pane.RootNode!, "src");
        workspace.Failing = (src.Path, WorkspaceError.AccessDenied);

        await pane.ExpandAsync(src);

        src.IsLoaded.Should().BeFalse();
        announcer.Messages.Should().Equal("You don't have permission to open src.");

        workspace.Failing = null;
        await pane.ExpandAsync(src);
        src.IsLoaded.Should().BeTrue("expanding it again tries again");
        pane.Tree.IsExpanded(src.Item!.Value).Should().BeTrue();
    });

    [Fact]
    public Task EnterOnAFileOpensItAndMovesTheFocusToItsEditor() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var src = Child(pane.RootNode!, "src");
        await pane.ExpandAsync(src);
        var main = Child(src, "main.cs");
        pane.Tree.SelectItem(main.Item!.Value);
        pane.Tree.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == pane.Tree);

        await KeyPresser.Post(
            pane.Tree.NativeHandle,
            KeyPresser.Return,
            () => window.Tabs.Current?.DocumentName == "main.cs"
        );

        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
        window.Editor.Value.Should().Be("class Main {}\n");
        window.Tabs.Count.Should().Be(1, "the file took the place of the untitled document still empty");
        window.Page.Document.Workspace.Should().BeSameAs(window.Workspace, "it's saved through the folder's workspace");
        window.Recent.Files.Should().StartWith(main.Path);
    });

    [Fact]
    public Task EnterOnAFolderExpandsAndCollapsesIt() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var docs = Child(pane.RootNode!, "Docs");
        pane.Tree.SelectItem(docs.Item!.Value);
        pane.Tree.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == pane.Tree);

        await KeyPresser.Post(pane.Tree.NativeHandle, KeyPresser.Return, () => pane.Tree.IsExpanded(docs.Item.Value));
        ChildTexts(pane, docs).Should().Equal("readme.md");

        await KeyPresser.Post(pane.Tree.NativeHandle, KeyPresser.Return, () => !pane.Tree.IsExpanded(docs.Item.Value));
        Window.FindFocus().Should().BeSameAs(pane.Tree);
        window.Tabs.Current!.Document.IsUntitled.Should().BeTrue("a folder opens no tab");
    });

    [Fact]
    public Task IsAnOutlineNamedExplorerWhoseItemsSayTheirStateAndLevel() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;

        pane.Heading.Label.Should().Be("Explorer");
        var info = AccessibilityInfo.Of(pane.Tree);
        info.Role.Should().Be(AccessibleRole.Outline);
        info.Name.Should().Be("Explorer");
        var rootItem = MsaaReader.ReadSelectedChild(pane.Tree.NativeHandle, ObjectId.Client)!;
        rootItem.Role.Should().Be(MsaaReader.RoleOutlineItem);
        rootItem.Name.Should().Be("project");
        (rootItem.State & MsaaReader.StateExpanded).Should().NotBe(0);

        pane.Tree.SelectItem(Child(root, "src").Item!.Value);
        var folder = MsaaReader.ReadSelectedChild(pane.Tree.NativeHandle, ObjectId.Client)!;
        folder.Name.Should().Be("src");
        (folder.State & MsaaReader.StateCollapsed).Should().NotBe(0, "a folder not yet expanded says collapsed");
        Int32.Parse(folder.Value!, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be(Int32.Parse(rootItem.Value!, System.Globalization.CultureInfo.InvariantCulture) + 1, "a child is a level below its folder");

        pane.Tree.SelectItem(Child(root, "a.txt").Item!.Value);
        var file = MsaaReader.ReadSelectedChild(pane.Tree.NativeHandle, ObjectId.Client)!;
        file.Name.Should().Be("a.txt");
        (file.State & (MsaaReader.StateExpanded | MsaaReader.StateCollapsed)).Should().Be(0, "a file neither expands nor collapses");
    });

    [Fact]
    public Task ControlShiftEFocusesTheExplorerOnceAFolderIsOpen() => WithWindow(async (window, announcer) => {
        window.Commands.Run(CommandId.Explorer).Should().BeFalse();
        announcer.Messages.Should().Equal("No folder is open. Open Folder, on the File menu, opens one.");
        window.Explorer.IsShown.Should().BeFalse("the explorer shows once a folder is open");

        await window.OpenFolderAsync(project);
        window.Tabs.FocusCurrent();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);

        window.Commands.Find(CommandId.Explorer)!.Shortcut.Should().Be("Ctrl+Shift+E");
        window.Commands.Run(CommandId.Explorer).Should().BeTrue();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Explorer.Tree);
    });

    [Fact]
    public Task OpenFolderAsksForAFolderAndShowsItsNameInTheTitle() => WithWindow(async (window, _) => {
        window.ChooseFolder = () => project;

        window.Commands.Run(CommandId.OpenFolder).Should().BeTrue();
        await Gui.WaitUntil(() => window.Explorer.RootNode is { IsLoaded: true });

        window.Workspace!.Root.Should().Be(project);
        window.Title.Should().Be("Untitled 1 - project - Punctum");
        window.Recent.Folders.Should().StartWith(project);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Explorer.Tree);
    });

    [Fact]
    public Task OpenFolderRunsFromItsChordWithControlOnBothKeys() => WithWindow((window, _) => {
        var asked = 0;
        window.ChooseFolder = () => {
            asked++;
            return null;
        };

        window.Chords.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.Chords.HandleKey((KeyCode)'O', KeyModifiers.Control).Should().BeTrue();

        asked.Should().Be(1);
        window.Workspace.Should().BeNull("the user canceled");
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpeningAnotherFolderClosesTheTabsAskingToSaveTheChanged() => WithWindow(async (window, _) => {
        var other = Path.Combine(top, "other");
        Directory.CreateDirectory(other);
        await window.OpenFolderAsync(project);
        window.Tabs.AddUntitled();
        window.Editor.WriteText("changed");
        List<string> asked = [];
        window.Tabs.AskToSave = name => {
            asked.Add(name);
            return SaveChangesAnswer.Cancel;
        };

        (await window.OpenFolderAsync(other)).Should().BeFalse("the user kept the changed tab");
        window.Workspace!.Root.Should().Be(project);
        window.Tabs.Count.Should().Be(2);

        window.Tabs.AskToSave = name => {
            asked.Add(name);
            return SaveChangesAnswer.DontSave;
        };
        (await window.OpenFolderAsync(other)).Should().BeTrue();

        asked.Should().Equal("Untitled 2", "Untitled 2");
        window.Tabs.Count.Should().Be(0, "a window shows one folder, and its tabs closed");
        window.Workspace!.Root.Should().Be(other);
        window.Explorer.RootNode!.Name.Should().Be("other");
        window.Title.Should().Be("other - Punctum");
    });

    [Fact]
    public Task OpeningAFolderThatIsntThereSaysSoAndTakesItOffTheList() => WithWindow(async (window, _) => {
        var gone = Path.Combine(top, "gone");
        List<string> errors = [];
        window.ShowError = errors.Add;

        (await window.OpenFolderAsync(gone)).Should().BeFalse();

        errors.Should().Equal($"The folder {gone} isn't there anymore.");
        window.Workspace.Should().BeNull();
        window.Recent.Folders.Should().NotContain(gone);
    });

    [Fact]
    public Task NewWindowOpensAnotherWindowWithAnUntitledDocument() => WithWindow((window, _) => {
        MainWindow? opened = null;
        window.WindowOpened += (_, another) => opened = another;

        window.Commands.Find(CommandId.NewWindow)!.Shortcut.Should().Be("Ctrl+Shift+N");
        window.Commands.Run(CommandId.NewWindow).Should().BeTrue();

        opened.Should().NotBeNull();
        opened.Should().NotBeSameAs(window);
        opened!.IsShown.Should().BeTrue();
        opened.Tabs.Count.Should().Be(1);
        opened.Tabs.Current!.Document.IsUntitled.Should().BeTrue();
        opened.Workspace.Should().BeNull();
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpenRecentListsTheFoldersThenTheFilesAndOpensTheOneChosen() => WithWindow(async (window, announcer) => {
        window.Commands.Run(CommandId.OpenRecent).Should().BeFalse("nothing was opened yet");
        announcer.Messages.Should().Equal("No folder or file was opened lately.");
        var file = Path.Combine(project, "a.txt");
        window.Recent.AddFile(file);
        window.Recent.AddFolder(project);
        window.Commands.Find(CommandId.OpenRecent)!.CanRun.Should().BeTrue();

        // The menu the command pops up; popping it up is modal, as the editor's context menu is.
        using var menu = RecentMenu.Build(window.Recent.Folders, window.Recent.Files, static (_, _) => { });

        menu.Items.Select(item => item.IsSeparator ? "-" : item.Label).Should().Equal(
            $"&1 project in {top}",
            "-",
            $"&2 a.txt in {project}"
        );
        menu.Items.Where(item => !item.IsSeparator).Select(item => item.Id)
            .Should().Equal(RecentMenu.FirstItemId, RecentMenu.FirstItemId + 1);

        await window.OpenRecentAsync(project, isFolder: true);
        window.Workspace!.Root.Should().Be(project);
        await window.OpenRecentAsync(file, isFolder: false);
        window.Tabs.Current!.DocumentName.Should().Be("a.txt");
        window.Recent.Files.Should().StartWith(file);
    });

    [Fact]
    public Task OpeningARecentFileThatIsntThereSaysSoAndTakesItOffTheList() => WithWindow(async (window, _) => {
        var gone = Path.Combine(project, "gone.txt");
        window.Recent.AddFile(gone);
        List<string> errors = [];
        window.ShowError = errors.Add;

        await window.OpenRecentAsync(gone, isFolder: false);

        errors.Should().Equal($"The file {gone} isn't there anymore.");
        window.Recent.Files.Should().NotContain(gone);
        window.Tabs.Current!.Document.IsUntitled.Should().BeTrue();
    });
}
