using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// The explorer: a folder opened from File, Open Folder shown as a tree, folders first then files by
/// name, loaded only as folders expand, without what <c>.gitignore</c> and the exclude settings hide;
/// Enter opens a file or toggles a folder; the tree's MSAA role, name, items and their states; one
/// folder per window, New Window, and Open Recent; renaming, deleting through a fake Recycle Bin,
/// new files and folders, the context menu's commands, and following changes on disk.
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
        "Stilion.Tests",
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

    public void Dispose() => FolderDeleter.Delete(top);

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
    private static Task WithWindow(
        Func<MainWindow, CapturingAnnouncer, Task> body,
        SettingsService? settings = null,
        RipgrepLocator? ripgrep = null
    ) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, settings: settings, ripgrep: ripgrep);
        // Never the user's bin.
        window.RecycleBin = new RecordingRecycleBin();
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
    public Task SearchesTheFolderWithTheRipgrepTheWindowFinds() {
        var missing = Path.Combine(top, "no-rg.exe");
        return WithWindow(async (window, _) => {
            await window.OpenFolderAsync(project);

            var list = async () => {
                await foreach (var _ in window.Workspace!.ListFilesAsync([], CancellationToken.None)) { }
            };

            var error = (await list.Should().ThrowAsync<WorkspaceException>()).Which;
            error.Error.Should().Be(WorkspaceError.ToolMissing);
            error.Message.Should().Contain(missing);
        }, ripgrep: new RipgrepLocator(null, top, name => name == RipgrepLocator.PathVariable ? missing : null));
    }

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
    public Task NewExcludeSettingsHideAndShowItemsInPlace() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        var src = Child(root, "src");
        await pane.ExpandAsync(src);
        pane.Tree.SelectItem(src.Item!.Value);

        await pane.ApplyExcludesAsync(["**/.git", "*.txt"]);

        ChildTexts(pane, root).Should().Equal("Docs", "empty", "src", ".gitignore", "Thumbs.db");
        Child(root, "src").Should().BeSameAs(src, "the tree isn't rebuilt");
        pane.Tree.IsExpanded(src.Item!.Value).Should().BeTrue("the expanded folders stay expanded");
        pane.SelectedNode.Should().BeSameAs(src, "the selection stays");
        src.Children.Select(child => child.Name).Should().Equal("Sub", ".gitignore", "main.cs", "util.cs");
        pane.Rules!.IsIgnored(Path.Combine(project, "debug.log"), isFolder: false).Should().BeTrue(".gitignore still counts");

        await pane.ApplyExcludesAsync(["**/.git", "*.txt"]);
        ChildTexts(pane, root).Should().Equal("Docs", "empty", "src", ".gitignore", "Thumbs.db");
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
        announcer.Messages.Should().Equal("No folder is open. To open one, use Open Folder on the File menu.");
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
        window.Title.Should().Be($"Untitled 1 - project - {App.Name}");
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

        window.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.HandleKey((KeyCode)'O', KeyModifiers.Control).Should().BeTrue();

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
        window.Title.Should().Be($"other - {App.Name}");
    });

    [Fact]
    public Task OpeningAnotherFolderGivesTheTreeTheFocusWithoutPassingThroughEachEditor() => WithWindow(async (window, _) => {
        var other = Path.Combine(top, "other");
        Directory.CreateDirectory(other);
        await window.OpenFolderAsync(project);
        window.Tabs.AddUntitled();
        window.Editor.WriteText("changed");
        window.Tabs.AddUntitled();
        window.Tabs.AddUntitled();
        window.Tabs.FocusCurrent();
        var focused = 0;
        foreach (var page in window.Tabs.Pages) {
            page.Editor.GotFocus += (_, e) => {
                e.Skip();
                focused++;
            };
        }

        window.Tabs.EmptyArea.GotFocus += (_, e) => {
            e.Skip();
            focused++;
        };
        window.Tabs.AskToSave = _ => SaveChangesAnswer.DontSave;

        (await window.OpenFolderAsync(other)).Should().BeTrue();

        window.Tabs.Count.Should().Be(0);
        focused.Should().Be(0, "no editor, nor the empty area, takes the focus as the tabs close");
        Window.FindFocus().Should().BeSameAs(window.Explorer.Tree, "the folder asked for takes it");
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

    // It may be there still: it stays on the list, and the user is told what is so.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ARecentItemThatCantBeLookedAtStaysOnTheList(bool isFolder) => WithWindow(async (window, _) => {
        var parent = Directory.CreateDirectory(Path.Combine(top, "barred")).FullName;
        var path = Path.Combine(parent, "item");
        if (isFolder) {
            Directory.CreateDirectory(path);
            window.Recent.AddFolder(path);
        } else {
            await File.WriteAllTextAsync(path, "text");
            window.Recent.AddFile(path);
        }

        List<string> errors = [];
        window.ShowError = errors.Add;

        using (new DeniedFolder(parent)) {
            await window.OpenRecentAsync(path, isFolder);
        }

        errors.Should().Equal(isFolder
            ? $"You don't have permission to open {path}."
            : "Stilion couldn't open item: you don't have permission to read it.");
        (isFolder ? window.Recent.Folders : window.Recent.Files).Should().Contain(path);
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
        opened.RipgrepController.Should().BeSameAs(window.RipgrepController, "one notification, and one download");
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpenRecentListsTheFoldersThenTheFilesAndOpensTheOneChosen() => WithWindow(async (window, announcer) => {
        window.Commands.Run(CommandId.OpenRecent).Should().BeFalse("nothing was opened yet");
        announcer.Messages.Should().Equal("No folder or file was opened recently.");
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

    /// <summary>The window's recycle bin, the fake <see cref="WithWindow"/> gave it.</summary>
    private static RecordingRecycleBin BinOf(MainWindow window) => (RecordingRecycleBin)window.RecycleBin;

    /// <summary>Selects <paramref name="node"/>, gives the tree the focus, and waits until it has it.</summary>
    private static async Task SelectAndFocus(ExplorerPane pane, ExplorerNode node) {
        pane.Tree.SelectItem(node.Item!.Value);
        pane.Tree.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == pane.Tree);
    }

    /// <summary>The item's label in the rename field, once the field is open.</summary>
    private static async Task<TextCtrl> WaitForRenameField(ExplorerPane pane) {
        await Gui.WaitUntil(() => pane.Tree.EditControl is not null);
        return pane.Tree.EditControl!;
    }

    // The tree is laid out right to left in Hebrew; a file's name still reads left to right as it's typed.
    [Fact]
    public Task TheRenameFieldReadsLeftToRightInHebrew() => Gui.Run(async () => {
        using InterfaceLanguageScope scope = new("he", SampleCatalogs.Good);
        var window = MainWindowBuilder.Build();
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            await window.OpenFolderAsync(project);
            var pane = window.Explorer;
            pane.Tree.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);
            var gitIgnore = Child(pane.RootNode!, ".gitignore");
            await SelectAndFocus(pane, gitIgnore);

            pane.BeginRename(gitIgnore);
            var field = await WaitForRenameField(pane);

            var style = NativeMethods.GetWindowLongPtr(field.NativeHandle, NativeWindowStyle.GwlExStyle);
            (style & NativeWindowStyle.WsExRtlReading).Should().Be(0);
            AccessibilityInfo.Of(field).Name.Should().Be("Rename .gitignore");
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task F2RenamesInPlaceAndTheOpenDocumentFollows() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        var a = Child(root, "a.txt");
        await window.OpenFileAsync(window.Workspace!, a.Path);
        await SelectAndFocus(pane, a);

        await KeyPresser.Post(pane.Tree.NativeHandle, KeyPresser.F2, () => pane.Tree.EditControl is not null);
        var field = pane.Tree.EditControl!;
        field.Value.Should().Be("a.txt");
        var info = AccessibilityInfo.Of(field);
        info.Role.Should().Be(AccessibleRole.Text, "the rename field is an editable text field");
        info.Name.Should().Be("Rename a.txt");
        Window.FindFocus().Should().BeSameAs(field);

        field.ChangeValue("zeta.txt");
        pane.Tree.EndEditLabel(a.Item!.Value, false);
        await Gui.WaitUntil(() => a.Name == "zeta.txt");

        File.Exists(Path.Combine(project, "zeta.txt")).Should().BeTrue();
        File.Exists(Path.Combine(project, "a.txt")).Should().BeFalse();
        a.Path.Should().Be(Path.Combine(project, "zeta.txt"));
        pane.Tree.GetItemText(a.Item!.Value).Should().Be("zeta.txt");
        ChildTexts(pane, root).Should().Equal(
            "Docs", "empty", "src", ".gitignore", "B.txt", "file2.txt", "file10.txt", "zeta.txt"
        );
        pane.Tree.Selection.Should().Be(a.Item.Value, "the item renamed stays selected");
        await Gui.WaitUntil(() => Window.FindFocus() == pane.Tree);
        window.Tabs.Current!.DocumentName.Should().Be("zeta.txt", "the open document follows its file");
        window.Page.Document.Path.Should().Be(a.Path);
        window.Title.Should().Be($"zeta.txt - project - {App.Name}");
        announcer.Messages.Should().Equal("Renamed a.txt to zeta.txt.");
    });

    [Fact]
    public Task RenamingAFolderMovesTheDocumentsOfItsFilesAndKeepsItExpanded() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var src = Child(pane.RootNode!, "src");
        await pane.ExpandAsync(src);
        await window.OpenFileAsync(window.Workspace!, Child(src, "main.cs").Path);

        (await pane.RenameAsync(src, "code")).Should().BeNull();

        var main = Path.Combine(project, "code", "main.cs");
        File.Exists(main).Should().BeTrue();
        pane.Tree.IsExpanded(src.Item!.Value).Should().BeTrue("the folder keeps its expansion");
        Child(src, "main.cs").Path.Should().Be(main, "its loaded children follow");
        ChildTexts(pane, pane.RootNode!).Take(3).Should().Equal("code", "Docs", "empty");
        window.Page.Document.Path.Should().Be(main);
        window.Page.LanguageName.Should().Be("C#");
    });

    [Fact]
    public Task RenamingToANameThatsTakenOrRefusedSaysWhyAndKeepsEditing() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var b = Child(pane.RootNode!, "B.txt");
        await SelectAndFocus(pane, b);

        pane.BeginRename(b);
        var field = await WaitForRenameField(pane);
        field.ChangeValue("A.TXT");
        pane.Tree.EndEditLabel(b.Item!.Value, false);

        await Gui.WaitUntil(() => announcer.Messages.Count == 1 && pane.Tree.EditControl is not null);
        announcer.Messages.Should().Equal("There's already an item named A.TXT in project. Choose another name.");
        pane.Tree.EditControl!.Value.Should().Be("A.TXT", "the name typed stays in the field");

        pane.Tree.EditControl!.ChangeValue("b:c.txt");
        pane.Tree.EndEditLabel(b.Item.Value, false);
        await Gui.WaitUntil(() => announcer.Messages.Count == 2 && pane.Tree.EditControl is not null);
        announcer.Messages[1].Should().Be("A name can't contain any of these characters: \\ / : * ? \" < > |");

        pane.Tree.EndEditLabel(b.Item.Value, true);
        await Gui.WaitUntil(() => pane.Tree.EditControl is null);
        File.Exists(Path.Combine(project, "B.txt")).Should().BeTrue();
        b.Name.Should().Be("B.txt");
    });

    [Fact]
    public Task RenamingToTheNameOfAHiddenItemSaysWhyAndKeepsEditing() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var b = Child(pane.RootNode!, "B.txt");

        // debug.log is there, hidden by .gitignore, so the workspace refuses the name.
        (await pane.RenameAsync(b, "debug.log")).Should().Be(
            "There's already an item named debug.log in project. Choose another name."
        );

        File.Exists(Path.Combine(project, "B.txt")).Should().BeTrue();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task EscapeCancelsRenaming() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var b = Child(pane.RootNode!, "B.txt");
        await SelectAndFocus(pane, b);
        pane.BeginRename(b);
        var field = await WaitForRenameField(pane);
        field.ChangeValue("renamed.txt");

        await KeyPresser.Post(field.NativeHandle, KeyPresser.Escape, () => pane.Tree.EditControl is null);

        pane.Tree.GetItemText(b.Item!.Value).Should().Be("B.txt");
        File.Exists(Path.Combine(project, "B.txt")).Should().BeTrue();
        File.Exists(Path.Combine(project, "renamed.txt")).Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
        await Gui.WaitUntil(() => Window.FindFocus() == pane.Tree);
    });

    [Fact]
    public Task TheOpenFolderIsntRenamedOrDeletedHere() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;

        pane.BeginRename(pane.RootNode!);
        (await pane.DeleteAsync(pane.RootNode!)).Should().BeFalse();

        pane.Tree.EditControl.Should().BeNull();
        Directory.Exists(project).Should().BeTrue();
        announcer.Messages.Should().Equal(
            "The open folder can't be renamed or deleted here.",
            "The open folder can't be renamed or deleted here."
        );
        window.Commands.Find(CommandId.RenameItem)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.DeleteItem)!.CanRun.Should().BeFalse();
    });

    [Fact]
    public Task DeleteAsksFirstAndYesSendsTheItemToTheRecycleBin() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        var a = Child(root, "a.txt");
        var b = Child(root, "B.txt");
        List<string> asked = [];
        pane.ConfirmDelete = name => {
            asked.Add(name);
            return (true, false);
        };
        await SelectAndFocus(pane, a);

        await KeyPresser.Post(pane.Tree.NativeHandle, KeyPresser.Delete, () => announcer.Messages.Count > 0);

        asked.Should().Equal("a.txt");
        BinOf(window).Recycled.Should().Equal(Path.Combine(project, "a.txt"));
        File.Exists(Path.Combine(project, "a.txt")).Should().BeFalse();
        root.Children.Should().NotContain(a);
        a.Item.Should().BeNull("it left the tree");
        pane.Tree.Selection.Should().Be(b.Item!.Value, "the selection goes to the next item");
        Window.FindFocus().Should().BeSameAs(pane.Tree);
        announcer.Messages.Should().Equal("Moved a.txt to the Recycle Bin.");
        window.Settings.Current.Files.ConfirmDelete.Should().BeTrue();
    });

    [Fact]
    public Task NoKeepsTheItem() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var a = Child(pane.RootNode!, "a.txt");
        pane.ConfirmDelete = _ => (false, true);

        (await pane.DeleteAsync(a)).Should().BeFalse();

        BinOf(window).Recycled.Should().BeEmpty();
        File.Exists(a.Path).Should().BeTrue();
        a.Item.Should().NotBeNull();
        announcer.Messages.Should().BeEmpty();
        window.Settings.Current.Files.ConfirmDelete.Should().BeTrue("Don't ask again counts only with Yes");
    });

    [Fact]
    public Task EscapeAnswersNoToTheQuestion() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var a = Child(pane.RootNode!, "a.txt");
        var press = DialogCloser.PressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5));

        (await pane.DeleteAsync(a)).Should().BeFalse();

        (await press).Should().BeTrue("Windows' question was shown, and Escape closed it");
        BinOf(window).Recycled.Should().BeEmpty();
        File.Exists(a.Path).Should().BeTrue();
        window.Settings.Current.Files.ConfirmDelete.Should().BeTrue();
    });

    [Fact]
    public Task EnterAnswersYesToTheQuestion() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var a = Child(pane.RootNode!, "a.txt");
        var press = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5));

        (await pane.DeleteAsync(a)).Should().BeTrue();

        (await press).Should().BeTrue();
        BinOf(window).Recycled.Should().Equal(a.Path);
    });

    [Fact]
    public Task DontAskAgainTurnsTheSettingOffAndTheNextDeleteAsksNothing() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        var asked = 0;
        pane.ConfirmDelete = _ => {
            asked++;
            return (true, true);
        };

        (await pane.DeleteAsync(Child(root, "a.txt"))).Should().BeTrue();
        window.Settings.Current.Files.ConfirmDelete.Should().BeFalse();
        (await pane.DeleteAsync(Child(root, "B.txt"))).Should().BeTrue();

        asked.Should().Be(1);
        BinOf(window).Recycled.Should().Equal(Path.Combine(project, "a.txt"), Path.Combine(project, "B.txt"));
        announcer.Messages.Should().Equal("Moved a.txt to the Recycle Bin.", "Moved B.txt to the Recycle Bin.");
    });

    [Fact]
    public Task WithTheSettingOffDeleteAsksNothing() {
        SettingsService settings = new(TestFolders.ForRun());
        var current = settings.Current;
        settings.Update(current with { Files = current.Files with { ConfirmDelete = false } });
        return WithWindow(async (window, _) => {
            await window.OpenFolderAsync(project);
            var pane = window.Explorer;
            pane.ConfirmDelete = _ => throw new InvalidOperationException("Deleting asked, with the setting off.");
            var docs = Child(pane.RootNode!, "Docs");

            (await pane.DeleteAsync(docs)).Should().BeTrue();

            Directory.Exists(Path.Combine(project, "Docs")).Should().BeFalse();
        }, settings);
    }

    [Fact]
    public Task DeletingAFileClosesItsTabUnlessItHasChangesWhichStayMarkedDeleted() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        pane.ConfirmDelete = _ => (true, false);
        var a = Child(root, "a.txt");
        var b = Child(root, "B.txt");
        var changed = await window.OpenFileAsync(window.Workspace!, a.Path);
        window.Editor.WriteText("kept ");
        await window.OpenFileAsync(window.Workspace!, b.Path);
        window.Tabs.Count.Should().Be(2);
        await SelectAndFocus(pane, b);

        (await pane.DeleteAsync(b)).Should().BeTrue();

        window.Tabs.Count.Should().Be(1, "the tab with no changes closed");
        Window.FindFocus().Should().BeSameAs(pane.Tree, "closing the tab moved no focus");
        window.Tabs.Current.Should().BeSameAs(changed);
        window.Title.Should().Be($"*a.txt - project - {App.Name}");

        (await pane.DeleteAsync(a)).Should().BeTrue();

        window.Tabs.Pages.Should().Equal([changed!], "a document with changes stays open");
        changed!.Document.IsDeletedFromDisk.Should().BeTrue();
        changed.Editor.Value.Should().Be("kept ");
        window.Tabs.Book.GetPageText(0).Should().Be("*a.txt (deleted)");
        window.Title.Should().Be($"*a.txt (deleted) - project - {App.Name}");

        (await window.Documents.SaveAsync(changed)).Should().BeTrue("saving writes the file again");
        File.ReadAllText(a.Path).Should().Be("kept ");
        changed.Document.IsDeletedFromDisk.Should().BeFalse();
        window.Title.Should().Be($"a.txt - project - {App.Name}");
    });

    [Fact]
    public Task DeletingTheOnlyOpenFileShowsTheEmptyAreaWithoutMovingTheFocus() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        pane.ConfirmDelete = _ => (true, false);
        var a = Child(pane.RootNode!, "a.txt");
        await window.OpenFileAsync(window.Workspace!, a.Path);
        window.Tabs.Count.Should().Be(1);
        await SelectAndFocus(pane, a);

        (await pane.DeleteAsync(a)).Should().BeTrue();

        window.Tabs.Count.Should().Be(0);
        window.Tabs.EmptyArea.IsShown.Should().BeTrue();
        Window.FindFocus().Should().BeSameAs(pane.Tree);
        window.Title.Should().Be($"project - {App.Name}");
    });

    [Fact]
    public Task DeleteSaysWhyItFailed() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        pane.ConfirmDelete = _ => (true, false);
        List<string> errors = [];
        window.ShowError = errors.Add;
        var a = Child(pane.RootNode!, "a.txt");
        BinOf(window).Failing = WorkspaceError.InUse;

        (await pane.DeleteAsync(a)).Should().BeFalse();
        BinOf(window).Failing = WorkspaceError.Other;
        (await pane.DeleteAsync(a)).Should().BeFalse();

        errors.Should().Equal(
            "a.txt is open in another program. Close it there and try again.",
            "Stilion couldn't move a.txt to the Recycle Bin. The log has the details."
        );
        a.Item.Should().NotBeNull("it stays in the tree");
    });

    [Fact]
    public Task RenamingAFileAnotherProgramHoldsSaysSo() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        List<string> errors = [];
        window.ShowError = errors.Add;
        var a = Child(pane.RootNode!, "a.txt");

        using (new FileStream(a.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            (await pane.RenameAsync(a, "held.txt")).Should().BeNull("the name is fine; the file is held");
        }

        errors.Should().Equal("a.txt is open in another program. Close it there and try again.");
        a.Name.Should().Be("a.txt");
    });

    [Fact]
    public Task NewFileAsksForANameMakesTheFileAndOpensIt() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var src = Child(pane.RootNode!, "src");
        string? offered = null;
        string? problem = null;
        pane.AskName = (title, initial, check) => {
            title.Should().Be("New File");
            offered = initial;
            problem = check("main.cs");
            return "new.cs";
        };
        pane.Tree.SelectItem(src.Item!.Value);

        window.Commands.Run(CommandId.NewFile).Should().BeTrue();
        await Gui.WaitUntil(() => window.Tabs.Current?.DocumentName == "new.cs");

        offered.Should().Be("New file.txt");
        problem.Should().Be("There's already an item named main.cs in src. Choose another name.");
        File.Exists(Path.Combine(project, "src", "new.cs")).Should().BeTrue();
        pane.Tree.IsExpanded(src.Item.Value).Should().BeTrue();
        var created = Child(src, "new.cs");
        pane.Tree.Selection.Should().Be(created.Item!.Value);
        ChildTexts(pane, src).Should().Equal("Sub", ".gitignore", "main.cs", "new.cs", "util.cs");
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
        window.Page.Document.Workspace.Should().BeSameAs(window.Workspace);
    });

    [Fact]
    public Task NewFolderGoesInTheSelectedFilesFolderWithANameNoItemHas() => WithWindow(async (window, _) => {
        Directory.CreateDirectory(Path.Combine(project, "New folder"));
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        string? offered = null;
        pane.AskName = (title, initial, _) => {
            title.Should().Be("New Folder");
            offered = initial;
            return initial;
        };
        await SelectAndFocus(pane, Child(root, "a.txt"));

        var created = await pane.CreateAsync(Child(root, "a.txt"), isFolder: true);

        offered.Should().Be("New folder (2)");
        Directory.Exists(Path.Combine(project, "New folder (2)")).Should().BeTrue();
        created!.Parent.Should().BeSameAs(root);
        created.IsFolder.Should().BeTrue();
        pane.Tree.Selection.Should().Be(created.Item!.Value);
        Window.FindFocus().Should().BeSameAs(pane.Tree, "a folder opens no tab");
        window.Tabs.Current!.Document.IsUntitled.Should().BeTrue();
    });

    [Fact]
    public Task CancelingTheNameMakesNothing() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var before = Directory.GetFileSystemEntries(project);
        pane.AskName = (_, _, _) => null;

        (await pane.CreateAsync(pane.RootNode!, isFolder: false)).Should().BeNull();

        Directory.GetFileSystemEntries(project).Should().BeEquivalentTo(before);
    });

    [Fact]
    public Task CopyPathAndCopyRelativePathPutThePathOnTheClipboard() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var src = Child(pane.RootNode!, "src");
        await pane.ExpandAsync(src);
        List<string> copied = [];
        pane.SetClipboardText = text => {
            copied.Add(text);
            return true;
        };
        pane.Tree.SelectItem(Child(src, "main.cs").Item!.Value);
        announcer.Clear();

        window.Commands.Run(CommandId.CopyPath).Should().BeTrue();
        window.Commands.Run(CommandId.CopyRelativePath).Should().BeTrue();

        copied.Should().Equal(Path.Combine(project, "src", "main.cs"), Path.Combine("src", "main.cs"));
        announcer.Messages.Should().Equal("Copied the path of main.cs.", "Copied the relative path of main.cs.");
    });

    [Fact]
    public Task CopyPathSaysWhenTheClipboardCantBeUsedAndAnnouncesNothing() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var src = Child(pane.RootNode!, "src");
        await pane.ExpandAsync(src);
        pane.SetClipboardText = _ => false;
        List<string> errors = [];
        window.ShowError = errors.Add;
        var main = Child(src, "main.cs");
        announcer.Clear();

        pane.CopyPath(main, isRelative: false).Should().BeFalse();
        pane.CopyPath(main, isRelative: true).Should().BeFalse();

        errors.Should().Equal(FailureMessages.ClipboardInUse, FailureMessages.ClipboardInUse);
        announcer.Messages.Should().BeEmpty("nothing was copied");
    });

    [Fact]
    public Task RevealInFileExplorerShowsTheSelectedItem() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        List<string> revealed = [];
        List<string> errors = [];
        window.ShowError = errors.Add;
        pane.RevealInFileExplorer = path => {
            revealed.Add(path);
            return revealed.Count == 1;
        };
        pane.Tree.SelectItem(Child(pane.RootNode!, "a.txt").Item!.Value);

        window.Commands.Run(CommandId.RevealInFileExplorer).Should().BeTrue();
        window.Commands.Run(CommandId.RevealInFileExplorer).Should().BeTrue();

        revealed.Should().Equal(Path.Combine(project, "a.txt"), Path.Combine(project, "a.txt"));
        errors.Should().Equal("Windows couldn't show a.txt in File Explorer.");
    });

    [Fact]
    public Task TheContextMenuHoldsTheExplorersCommandsInGroups() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;

        using (var onRoot = window.ExplorerMenu.Build()) {
            onRoot.Items.Select(item => item.IsSeparator ? "-" : item.Label).Should().Equal(
                "New &File...",
                "New F&older...",
                "-",
                "&Reveal in File Explorer",
                "-",
                "Copy &Path",
                "Copy Relati&ve Path",
                "-",
                "Re&name\tF2",
                "&Delete\tDelete"
            );
            onRoot.Items.Where(item => !item.IsSeparator && !item.IsEnabled).Select(item => item.Id).Should().Equal(
                [(int)CommandId.RenameItem, (int)CommandId.DeleteItem],
                "the open folder itself isn't renamed or deleted here"
            );
        }

        pane.Tree.SelectItem(Child(pane.RootNode!, "a.txt").Item!.Value);
        using var onFile = window.ExplorerMenu.Build();
        onFile.Items.Where(item => !item.IsSeparator).Should().OnlyContain(item => item.IsEnabled);
    });

    [Fact]
    public Task TheApplicationsKeyOpensTheContextMenuOnTheSelectedItem() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        await SelectAndFocus(pane, Child(pane.RootNode!, "a.txt"));
        var read = PopupMenuCloser.ReadAndPressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5));

        KeyPresser.OpenContextMenuFromTheKeyboard(pane.Tree.NativeHandle);

        var menu = await read;
        menu.Should().NotBeNull("the context menu opened");
        menu!.Value.Items.Where(item => item.Role == MsaaReader.RoleMenuItem).Select(item => item.Name!.Split('\t')[0])
            .Should().Contain(["New File...", "Rename", "Delete"]);
        window.ExplorerMenu.TimesShown.Should().Be(1);
        pane.SelectedNode!.Name.Should().Be("a.txt");
    });

    [Fact]
    public Task AFileCreatedOnDiskAppearsInItsLoadedFolderWithoutMovingTheSelectionOrTheFocus() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        pane.IsWatching.Should().BeTrue();
        var src = Child(root, "src");
        await pane.ExpandAsync(src);
        var b = Child(root, "B.txt");
        var item = b.Item!.Value;
        await SelectAndFocus(pane, b);

        Write("Abc.txt");
        Write("src/Sub/unseen.txt");
        await Gui.WaitUntil(() => root.Children.Any(child => child.Name == "Abc.txt"));

        ChildTexts(pane, root).Should().Equal(
            "Docs", "empty", "src", ".gitignore", "a.txt", "Abc.txt", "B.txt", "file2.txt", "file10.txt"
        );
        pane.Tree.Selection.Should().Be(item, "the selection stays on its item");
        b.Item.Should().Be(item, "the tree wasn't rebuilt");
        pane.Tree.IsExpanded(src.Item!.Value).Should().BeTrue("the expanded folders stay expanded");
        Window.FindFocus().Should().BeSameAs(pane.Tree);
        Child(src, "Sub").IsLoaded.Should().BeFalse("a change in a folder not loaded does nothing");
        announcer.Messages.Should().BeEmpty("a change elsewhere says nothing");
    });

    [Fact]
    public Task AChangeInAFolderNotLoadedDoesNothing() => WithWindow(async (window, _) => {
        ListingWorkspace workspace = new(project);
        var pane = window.Explorer;
        await pane.ShowFolderAsync(workspace, FilesSettings.DefaultExcludes);
        var src = Child(pane.RootNode!, "src");
        Write("src/new.txt");

        await pane.ApplyChangesAsync([
            new WorkspaceChange(WorkspaceChangeKind.Created, Path.Combine(project, "src", "new.txt")),
            new WorkspaceChange(WorkspaceChangeKind.Deleted, Path.Combine(project, "src", "main.cs")),
        ]);

        src.IsLoaded.Should().BeFalse();
        src.Children.Should().BeEmpty();
        workspace.Listed.Should().Equal([workspace.Root], "nothing is listed for a folder not loaded");
    });

    [Fact]
    public Task AnIgnoredFileCreatedOnDiskStaysHidden() => WithWindow(async (window, _) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;

        Write("trace.log");
        Write("marker.txt");
        await Gui.WaitUntil(() => root.Children.Any(child => child.Name == "marker.txt"));

        root.Children.Should().NotContain(child => child.Name == "trace.log");
    });

    [Fact]
    public Task ADeletedSelectedItemMovesTheSelectionToItsNeighborAndSaysSo() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        var file10 = Child(root, "file10.txt");
        var file2 = Child(root, "file2.txt");
        await SelectAndFocus(pane, file10);

        File.Delete(file10.Path);
        await Gui.WaitUntil(() => file10.Item is null);

        pane.Tree.Selection.Should().Be(file2.Item!.Value, "the last item's neighbor is the one before it");
        Window.FindFocus().Should().BeSameAs(pane.Tree);
        announcer.Messages.Should().Equal("file10.txt was deleted. file2.txt is selected.");
    });

    [Fact]
    public Task AFolderRenamedOnDiskKeepsItsPlaceItsChildrenAndTheSelection() => WithWindow(async (window, announcer) => {
        await window.OpenFolderAsync(project);
        var pane = window.Explorer;
        var root = pane.RootNode!;
        var src = Child(root, "src");
        await pane.ExpandAsync(src);
        await SelectAndFocus(pane, src);

        Directory.Move(Path.Combine(project, "src"), Path.Combine(project, "zsrc"));
        await Gui.WaitUntil(() => src.Name == "zsrc");

        ChildTexts(pane, root).Take(3).Should().Equal("Docs", "empty", "zsrc");
        pane.Tree.Selection.Should().Be(src.Item!.Value);
        pane.Tree.IsExpanded(src.Item.Value).Should().BeTrue();
        Child(src, "main.cs").Path.Should().Be(Path.Combine(project, "zsrc", "main.cs"));
        announcer.Messages.Should().Equal("src was renamed to zsrc.");
    });

    [Fact]
    public Task ARescanReloadsTheLoadedFoldersInPlace() => WithWindow(async (window, _) => {
        ListingWorkspace workspace = new(project);
        var pane = window.Explorer;
        await pane.ShowFolderAsync(workspace, FilesSettings.DefaultExcludes);
        var root = pane.RootNode!;
        var src = Child(root, "src");
        await pane.ExpandAsync(src);
        var docs = Child(root, "Docs");
        var docsItem = docs.Item!.Value;
        pane.Tree.SelectItem(docsItem);
        Write("src/added.cs");
        File.Delete(Path.Combine(project, "a.txt"));

        await pane.ApplyChangesAsync([new WorkspaceChange(WorkspaceChangeKind.Rescan, project)]);

        ChildTexts(pane, src).Should().Equal("Sub", ".gitignore", "added.cs", "main.cs", "util.cs");
        root.Children.Should().NotContain(child => child.Name == "a.txt");
        docs.Item.Should().Be(docsItem, "what didn't change keeps its item");
        pane.Tree.Selection.Should().Be(docsItem);
        pane.Tree.IsExpanded(src.Item!.Value).Should().BeTrue();
        Child(src, "Sub").IsLoaded.Should().BeFalse("a folder not loaded isn't listed");
    });
}
