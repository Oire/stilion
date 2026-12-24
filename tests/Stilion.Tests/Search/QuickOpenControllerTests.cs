using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Tests.Ui.Panes;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using WxKit;
using UiMethods = Oire.Stilion.Tests.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// Quick Open in a main window, with ripgrep and files on the disk: what is listed, and in which order, with a folder and
/// without, how it follows the disk and the settings, what opens and where, what is said, and where the focus goes.
/// </summary>
public sealed class QuickOpenControllerTests: IDisposable {
    private const string Missing = "Search needs ripgrep, which wasn't found.";

    private readonly string top = Directory.CreateTempSubdirectory("stilion-quick-").FullName;
    private readonly string project;
    private readonly SettingsService settings;

    public QuickOpenControllerTests() {
        project = Path.Combine(top, "project");
        settings = new SettingsService(TestFolders.ForRun());
        Write("project/.git/config");
        Write("project/.gitignore", "*.log\n");
        Write("project/a.cs", Lines("a"));
        Write("project/b.cs", Lines("b"));
        Write("project/debug.log");
        Write("project/src/deep/c.cs", Lines("c"));
        Write("other/outside.cs", Lines("outside"));
        Write("other/second.cs", Lines("second"));
    }

    public void Dispose() => Directory.Delete(top, recursive: true);

    /// <summary>Twenty lines, "a 1" and on.</summary>
    private static string Lines(string name) => String.Concat(Enumerable.Range(1, 20).Select(line => $"{name} {line}\n"));

    private string Full(string path) => Path.Combine(top, path.Replace('/', '\\'));

    private void Write(string path, string text = "x\n") {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(path))!);
        File.WriteAllText(Full(path), text);
    }

    private void SetRecent(params string[] paths) => settings.Update(settings.Current with {
        Recent = settings.Current.Recent with { Files = [.. paths.Select(Full)] },
    });

    /// <summary>Runs <paramref name="body"/> with a window shown in the background, on the project unless there's to be no folder.</summary>
    private Task WithWindow(
        Func<MainWindow, CapturingAnnouncer, Task> body,
        bool hasFolder = true,
        RipgrepLocator? ripgrep = null
    ) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, settings: settings, ripgrep: ripgrep ?? TestRipgrep.Require());
        window.RecycleBin = new RecordingRecycleBin();
        window.Notifications.IsAppActive = static () => true;
        window.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
        try {
            MainWindowBuilder.ShowInBackground(window);
            if (hasFolder) {
                await window.OpenFolderAsync(project);
                window.Tabs.FocusCurrent();
            }

            announcer.Clear();
            await body(window, announcer);
        } finally {
            if (!window.IsDisposed) {
                // ripgrep runs in the folder, which then can't be deleted.
                await WaitForFiles(window);
                window.Destroy();
            }

            // Its watch goes with it, before the folder does.
            await Gui.WaitUntil(() => window.IsDisposed);
        }
    });

    /// <summary>
    /// Shows Quick Open, runs <paramref name="use"/> while it waits for the user, cancels it unless that closed it, and
    /// completes once what was chosen is open. <paramref name="atFirst"/> runs just before it shows: ripgrep may have listed
    /// the files again by the time <paramref name="use"/> does.
    /// </summary>
    private static async Task Open(MainWindow window, Func<QuickOpenDialog, Task> use, Action<QuickOpenDialog>? atFirst = null) {
        Task? working = null;
        window.QuickOpen.ShowDialog = dialog => {
            atFirst?.Invoke(dialog);
            dialog.Initializing += (_, _) => Application.Post(() => working = Use(dialog));
            return dialog.ShowModal();
        };
        await window.QuickOpen.ShowAsync();
        await working!;

        async Task Use(QuickOpenDialog dialog) {
            var isChosen = false;
            dialog.ItemChosen += (_, _) => isChosen = true;
            try {
                await use(dialog);
            } finally {
                if (!isChosen && !dialog.IsDisposed && dialog.IsModal) {
                    dialog.EndModal(StandardId.Cancel);
                }
            }
        }
    }

    /// <summary>Waits until the folder's files are listed.</summary>
    private static Task WaitForFiles(MainWindow window) => Gui.WaitUntil(() => !window.QuickOpen.Files.IsListing);

    /// <summary>Types <paramref name="text"/> once the files are there, and presses OK.</summary>
    private static Task Choose(MainWindow window, string text) => Open(window, async dialog => {
        await WaitForFiles(window);
        dialog.Filter.Value = text;
        ButtonClicker.Click(dialog, dialog.OkButton);
    });

    private static (string Name, int Line, int Column) Place(MainWindow window) {
        var page = window.Page;
        var position = page.Editor.InsertionPoint;
        return (page.DocumentName, page.Lines.GetLine(position) + 1, page.Lines.GetColumn(position));
    }

    [Fact]
    public Task ListsTheFolderFilesAndOpensOneAtItsLine() => WithWindow(async (window, announcer) => {
        await Open(window, async dialog => {
            await WaitForFiles(window);
            dialog.List.Items.Should().Equal(".gitignore", "a.cs", "b.cs", @"c.cs, src\deep");
            dialog.Filter.Value = "c.cs:12";
            ButtonClicker.Click(dialog, dialog.OkButton);
        });

        Place(window).Should().Be(("c.cs", 12, 1));
        window.Page.Document.Workspace.Should().BeSameAs(window.Workspace);
        window.Editor.HasFocus.Should().BeTrue();
        window.Recent.Files[0].Should().Be(Full("project/src/deep/c.cs"));

        // Open already, at a column, and past its ends.
        await Choose(window, "a.cs");
        Place(window).Should().Be(("a.cs", 1, 1));
        await Choose(window, "c:3:2");
        Place(window).Should().Be(("c.cs", 3, 2));
        await Choose(window, "a.cs:999:999");
        Place(window).Should().Be(("a.cs", 21, 1));
        window.Tabs.Count.Should().Be(2);
        announcer.Messages.Should().BeEmpty("the screen reader reads the editor");
    });

    [Fact]
    public Task GoesToALineOfTheCurrentFileBeforeTheDialogCloses() => WithWindow(async (window, _) => {
        await window.OpenAsync(Full("project/a.cs"));
        window.Explorer.Tree.SetFocus();

        await Open(window, dialog => {
            dialog.Filter.Value = ":5";
            ButtonClicker.Click(dialog, dialog.OkButton);
            Place(window).Should().Be(("a.cs", 5, 1), "the screen reader reads the line as the focus comes back");
            return Task.CompletedTask;
        });
        Place(window).Should().Be(("a.cs", 5, 1));
        window.Editor.HasFocus.Should().BeTrue();

        // By its own name too.
        await Open(window, async dialog => {
            await WaitForFiles(window);
            dialog.Filter.Value = "a.cs:7:3";
            ButtonClicker.Click(dialog, dialog.OkButton);
            Place(window).Should().Be(("a.cs", 7, 3));
        });
        Place(window).Should().Be(("a.cs", 7, 3));
    });

    [Fact]
    public Task ADoubleClickInTheListOpensTheFile() => WithWindow(async (window, _) => {
        // LBN_DBLCLK (WinUser.h).
        const int doubleClicked = 2;

        await Open(window, async dialog => {
            await WaitForFiles(window);
            dialog.Filter.Value = "b.cs:4";
            // wxWidgets takes no double click away from an item, looking where the pointer was as the message came: the
            // dialog goes there, since a test never moves the pointer.
            var pointer = UiMethods.GetMessagePos();
            var item = dialog.List.ClientToScreen(new Point(20, 5));
            var place = dialog.Position;
            dialog.Position = new Point(place.X + (short)pointer - item.X, place.Y + (short)(pointer >> 16) - item.Y);
            ButtonClicker.Notify(dialog, dialog.List, doubleClicked);
        });

        Place(window).Should().Be(("b.cs", 4, 1));
        window.Editor.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task RecentFilesComeFirstAndTheCurrentOneLastAmongThem() {
        SetRecent("project/src/deep/c.cs", "project/debug.log", "project/gone.cs", "other/second.cs", "project/a.cs");
        return WithWindow(async (window, _) => {
            await window.OpenAsync(Full("other/outside.cs"));
            await window.OpenAsync(Full("project/b.cs"));

            await Open(window, async dialog => {
                await WaitForFiles(window);
                dialog.List.Items.Should().Equal(
                    [
                        $"outside.cs, {Full("other")}",
                        @"c.cs, src\deep",
                        "a.cs",
                        "b.cs",
                        ".gitignore",
                    ],
                    "an ignored file, one that's gone and another folder's recent one aren't there"
                );
            });
        });
    }

    [Fact]
    public Task WithNoFolderItListsTheOpenAndRecentFilesThere() {
        SetRecent("other/second.cs", "project/gone.cs", "project/a.cs");
        return WithWindow(async (window, announcer) => {
            await window.OpenAsync(Full("other/outside.cs"));
            await Open(window, async dialog => {
                await Gui.WaitUntil(() => dialog.List.Items.Count == 3);
                dialog.List.Items.Should().Equal(
                    $"second.cs, {Full("other")}", $"a.cs, {project}", $"outside.cs, {Full("other")}"
                );
                dialog.Filter.Value = "a.cs:2";
                ButtonClicker.Click(dialog, dialog.OkButton);
            });

            Place(window).Should().Be(("a.cs", 2, 1));
            announcer.Messages.Should().BeEmpty();
        }, hasFolder: false);
    }

    [Fact]
    public Task FollowsTheDiskWhileItIsOpen() => WithWindow(async (window, announcer) => await Open(window, async dialog => {
        await WaitForFiles(window);

        Write("project/new.log");
        Write("project/new.cs");
        await Gui.WaitUntil(() => dialog.List.Items.Contains("new.cs"));
        dialog.List.Items.Should().NotContain("new.log");

        Directory.Move(Full("project/src/deep"), Full("project/src/moved"));
        await Gui.WaitUntil(() => dialog.List.Items.Contains(@"c.cs, src\moved"));
        dialog.List.Items.Should().NotContain(@"c.cs, src\deep");

        Write("project/.gitignore", "*.log\nnew.*\n");
        await Gui.WaitUntil(() => !dialog.List.Items.Contains("new.cs"));
        File.Delete(Full("project/a.cs"));
        await Gui.WaitUntil(() => !dialog.List.Items.Contains("a.cs"));
        announcer.Messages.Should().BeEmpty();
    }));

    [Fact]
    public Task HasWhatChangedOnTheDiskBetweenTwoOpenings() => WithWindow(async (window, _) => {
        await Open(window, _ => WaitForFiles(window));
        window.QuickOpen.Files.Files.Should().HaveCount(4);
        Write("project/new.cs");
        Write("project/new.log");

        await Open(window, async dialog => {
            await WaitForFiles(window);
            dialog.List.Items.Should().HaveCount(5).And.Contain("new.cs");
        }, static dialog => dialog.List.Items.Should().HaveCount(4, "what was there shows at once"));
    });

    [Fact]
    public Task TheExcludeSettingsApplyAsTheyChange() => WithWindow(async (window, _) => {
        await Open(window, _ => WaitForFiles(window));

        settings.Update(settings.Current with {
            Files = settings.Current.Files with { Excludes = [.. FilesSettings.DefaultExcludes, "src"] },
        });

        await Open(window, async dialog => {
            dialog.List.Items.Should().NotContain(@"c.cs, src\deep");
            await WaitForFiles(window);
            dialog.List.Items.Should().Equal(".gitignore", "a.cs", "b.cs");
        });
    });

    [Fact]
    public Task WithoutRipgrepItListsTheOpenAndRecentFilesAndSaysWhyOnce() {
        SetRecent("project/src/deep/c.cs", "project/gone.cs", "other/second.cs");
        return WithWindow(async (window, announcer) => {
            await window.OpenFolderAsync(project);
            await window.OpenAsync(Full("project/b.cs"));
            announcer.Clear();

            await Open(window, async dialog => {
                await Gui.WaitUntil(() => dialog.List.Items.Count == 2);
                dialog.List.Items.Should().Equal(@"c.cs, src\deep", "b.cs");
                await Gui.WaitUntil(() => announcer.Messages.Count > 0);
                Write("project/new.cs");
                await Task.Delay(1500);
                announcer.Messages.Should().Equal(Missing);
                window.Notifications.For(window).Should().ContainSingle().Which.Message.Should().Be(Missing);

                dialog.Filter.Value = "c.cs";
                ButtonClicker.Click(dialog, dialog.OkButton);
            });

            Place(window).Name.Should().Be("c.cs");
        }, hasFolder: false, new RipgrepLocator(null, top, static _ => null));
    }

    [Fact]
    public Task AListingThatWorksTakesTheNotificationAway() => WithWindow(async (window, announcer) => {
        window.RipgrepController.TellMissing(window);
        window.Notifications.For(window).Should().ContainSingle();

        await Open(window, _ => WaitForFiles(window));

        window.Notifications.For(window).Should().BeEmpty();
    });

    [Fact]
    public Task AFolderThatCannotBeListedSaysWhyOnce() => WithWindow(async (window, announcer) => {
        SearchedWorkspace workspace = new(project) { GivesLists = true };
        window.QuickOpen.Files.Follow(workspace);

        await Open(window, async dialog => {
            await Gui.WaitUntil(() => workspace.Lists.Count == 1);
            workspace.Lists[0].Fail(new WorkspaceException(WorkspaceError.Other, project, "Listing fails in this test."));
            await WaitForFiles(window);
            window.QuickOpen.Files.Use();
            await Gui.WaitUntil(() => workspace.Lists.Count == 2);
            workspace.Lists[1].Fail(new WorkspaceException(WorkspaceError.Other, project, "Listing fails in this test."));
            await WaitForFiles(window);
        });

        announcer.Messages.Should().Equal($"Stilion couldn't search {project}. The log has the details.");
    });

    [Fact]
    public Task AnotherFolderClosesTheDialogAndNothingOfTheOldOneOpens() => WithWindow(async (window, _) => {
        await window.OpenAsync(Full("project/a.cs"));
        await Open(window, async dialog => {
            await WaitForFiles(window);
            await window.OpenFolderAsync(Full("other"));
            await Gui.WaitUntil(() => dialog.IsDisposed || !dialog.IsModal);
        });

        window.Tabs.Count.Should().Be(0);
        window.Explorer.Tree.HasFocus.Should().BeTrue("the user asked for the folder");
        await Open(window, async dialog => {
            await WaitForFiles(window);
            dialog.List.Items.Should().Equal("outside.cs", "second.cs");
        });
    });

    /// <summary>
    /// Chooses a.cs, runs <paramref name="goOn"/> while it's still being read, then lets the reading end.
    /// </summary>
    private async Task GoOnWhileReading(MainWindow window, Func<SearchedWorkspace, Task> goOn, string chosen = "a.cs") {
        TaskCompletionSource reading = new();
        TaskCompletionSource gate = new();
        SearchedWorkspace workspace = new(project) {
            GivesLists = true,
            BeforeRead = async name => {
                if (name == "a.cs") {
                    reading.TrySetResult();
                    await gate.Task;
                }
            },
        };
        window.QuickOpen.Files.Follow(workspace);
        var opening = Open(window, async dialog => {
            await Gui.WaitUntil(() => workspace.Lists.Count == 1);
            workspace.Lists[0].End("a.cs", "b.cs");
            await WaitForFiles(window);
            dialog.Filter.Value = chosen;
            ButtonClicker.Click(dialog, dialog.OkButton);
        });
        await reading.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await goOn(workspace);
        gate.SetResult();
        await opening;
    }

    [Fact]
    public Task ASlowFileWhoseDialogShowsOpensAtItsLine() => WithWindow(async (window, _) => {
        var openings = window.Documents.Openings;
        openings.Delay = TimeSpan.FromMilliseconds(20);

        await GoOnWhileReading(window, _ => Gui.WaitUntil(() => openings.Shown?.Dialog is { IsModal: true }), "a.cs:2");

        window.Page.DocumentName.Should().Be("a.cs");
        window.Page.Lines.GetLine(window.Editor.InsertionPoint).Should().Be(1);
        window.Editor.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task AFileOfTheOldFolderStillBeingReadDoesNotOpen() => WithWindow(async (window, _) => {
        await GoOnWhileReading(window, _ => {
            window.QuickOpen.Files.Follow(new LocalWorkspace(Full("other")));
            return Task.CompletedTask;
        });

        window.Page.Document.IsUntitled.Should().BeTrue();
    });

    [Fact]
    public Task AFileStillBeingReadDoesNotComeOverAnotherTab() => WithWindow(async (window, _) => {
        EditorPage? other = null;
        await GoOnWhileReading(window, _ => {
            window.Commands.Run(CommandId.New).Should().BeTrue();
            other = window.Page;
            window.Explorer.Tree.SetFocus();
            return Task.CompletedTask;
        });

        window.Page.Should().BeSameAs(other);
        window.Tabs.Count.Should().Be(2);
        window.Tabs.Pages.Should().OnlyContain(static page => page.Document.IsUntitled);
        window.Explorer.Tree.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task AFileStillBeingReadDoesNotComeOverTheNextOneChosen() => WithWindow(async (window, _) => {
        await GoOnWhileReading(window, workspace => Open(window, async dialog => {
            await Gui.WaitUntil(() => workspace.Lists.Count == 2);
            workspace.Lists[1].End("a.cs", "b.cs");
            await WaitForFiles(window);
            dialog.Filter.Value = "b.cs";
            ButtonClicker.Click(dialog, dialog.OkButton);
        }));

        window.Page.DocumentName.Should().Be("b.cs");
        window.Tabs.Count.Should().Be(1);
        window.Editor.HasFocus.Should().BeTrue();
    });

    // In the tab that is current all along.
    [Fact]
    public Task AFileStillBeingReadDoesNotComeOverALineChosenInTheCurrentOne() => WithWindow(async (window, _) => {
        await window.OpenAsync(Full("project/b.cs"));

        await GoOnWhileReading(window, workspace => Open(window, async dialog => {
            await Gui.WaitUntil(() => workspace.Lists.Count == 2);
            workspace.Lists[1].End("a.cs", "b.cs");
            dialog.Filter.Value = ":5";
            ButtonClicker.Click(dialog, dialog.OkButton);
        }));

        ShouldBeAloneAt(window, 5);
    });

    [Theory]
    [InlineData(KeyPresser.Return, true)]
    [InlineData(KeyPresser.Escape, false)]
    public Task AFileStillBeingReadDoesNotComeOverGoToLineUnlessCanceled(int key, bool goes) => WithWindow(async (window, _) => {
        var page = (await window.OpenAsync(Full("project/b.cs")))!;

        await GoOnWhileReading(window, async _ => {
            // The line filled in.
            page.GoToPosition(page.PositionOf(6, 2));
            var closing = DialogCloser.PressWhenShown(key, TimeSpan.FromSeconds(5), "Go to Line", null);
            window.Commands.Run(CommandId.GoToLine).Should().BeTrue();
            (await closing).Should().BeTrue();
        });

        if (goes) {
            ShouldBeAloneAt(window, 7);
        } else {
            window.Page.DocumentName.Should().Be("a.cs", "the user stayed where they were");
        }
    });

    // The file read opens meanwhile, behind the dialog.
    [Fact]
    public Task GoToLineComesBackToTheFileItWasAskedIn() => WithWindow(async (window, _) => {
        var page = (await window.OpenAsync(Full("project/b.cs")))!;
        page.GoToPosition(page.PositionOf(6, 2));
        var other = Full("project/a.cs");
        Task<EditorPage?>? opening = null;
        var closing = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5), "Go to Line", null, _ => {
            Application.Post(() => opening = window.OpenAsync(other));
            SpinWait.SpinUntil(() => opening?.IsCompleted == true, TimeSpan.FromSeconds(5));
        });

        window.Commands.Run(CommandId.GoToLine).Should().BeTrue();
        (await closing).Should().BeTrue();

        opening!.IsCompletedSuccessfully.Should().BeTrue();
        window.Tabs.Count.Should().Be(2);
        Place(window).Should().Be(("b.cs", 7, 1));
        window.Editor.HasFocus.Should().BeTrue();
    });

    // A large file opens in a page of its own, which takes the empty one's place, behind the dialog.
    [Fact]
    public Task GoToLineInAnEmptyPageThatWentGoesNowhere() => WithWindow(async (window, _) => {
        window.Documents.PiecewiseLength = 1;
        var blank = window.Page;
        Task<EditorPage?>? opening = null;
        var closing = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5), "Go to Line", null, _ => {
            Application.Post(() => opening = window.OpenAsync(Full("project/a.cs")));
            SpinWait.SpinUntil(() => opening?.IsCompleted == true, TimeSpan.FromSeconds(5));
        });

        window.Commands.Run(CommandId.GoToLine).Should().BeTrue();
        (await closing).Should().BeTrue();

        opening!.IsCompletedSuccessfully.Should().BeTrue();
        blank.IsDisposed.Should().BeTrue();
        ShouldBeAlone(window);
        window.Editor.HasFocus.Should().BeTrue();

        static void ShouldBeAlone(MainWindow window) {
            window.Tabs.Count.Should().Be(1);
            window.Page.DocumentName.Should().Be("a.cs");
            window.Editor.InsertionPoint.Should().Be(0);
        }
    });

    [Fact]
    public Task AFileStillBeingReadDoesNotComeOverTheCurrentOneOpenedAgain() => WithWindow(async (window, _) => {
        await window.OpenAsync(Full("project/b.cs"));

        // As the explorer, File, Open and the command line do.
        await GoOnWhileReading(window, async _ => await window.OpenAsync(Full("project/b.cs")));

        ShouldBeAloneAt(window, 1);
    });

    [Fact]
    public Task AFileStillBeingReadDoesNotComeOverAMatchFindGoesTo() => WithWindow(async (window, _) => {
        await window.OpenAsync(Full("project/b.cs"));
        window.FindReplace.ShowFind();
        window.FindReplace.Dialog!.FindField.ChangeValue("b 9");
        window.FindReplace.Dialog.Hide();

        await GoOnWhileReading(window, _ => {
            window.Commands.Run(CommandId.FindNext).Should().BeTrue();
            return Task.CompletedTask;
        });

        window.Page.DocumentName.Should().Be("b.cs");
        window.Editor.SelectionLength.Should().Be(3);
        window.Tabs.Count.Should().Be(1);
    });

    // The match's file takes the blank tab's place, so the tab stays the same one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AFileStillBeingReadDoesNotComeOverASearchResult(bool isOpen) => WithWindow(async (window, _) => {
        if (isOpen) {
            await window.OpenAsync(Full("project/b.cs"));
        }

        await GoOnWhileReading(window, async workspace => {
            window.Search.FindWorkspace = () => workspace;
            window.Commands.Run(CommandId.Search);
            window.SearchPane.QueryField!.ChangeValue("b 3");
            var searching = window.Search.SearchAsync();
            await Gui.WaitUntil(() => workspace.Runs.Count == 1);
            workspace.Runs[0].Find([new("b.cs", [new SearchMatch("b.cs", 3, 1, 3, "b 3")])]);
            workspace.Runs[0].End(1, 1);
            await searching;
            await window.Search.GoAsync(forward: true);
        });

        window.Page.GetText(window.Editor.SelectionStart, window.Editor.SelectionLength).Should().Be("b 3");
        window.Tabs.Count.Should().Be(1);
        window.Editor.HasFocus.Should().BeTrue();
    });

    /// <summary>b.cs is the only file open, its caret at the start of <paramref name="line"/>, and has the focus.</summary>
    private static void ShouldBeAloneAt(MainWindow window, int line) {
        Place(window).Should().Be(("b.cs", line, 1));
        window.Tabs.Count.Should().Be(1);
        window.Editor.HasFocus.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EscapeGivesTheFocusBack(bool isFromSearchField) => WithWindow(async (window, _) => {
        window.Commands.Run(CommandId.Search);
        var field = window.SearchPane.QueryField!;
        field.ChangeValue("some words");
        field.Select(2..4);
        Window focused = isFromSearchField ? field : window.Explorer.Tree;
        focused.SetFocus();

        // The shortcut itself, wherever the focus is.
        var closing = DialogCloser.PressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5), "Go to File", null);
        var shown = 0;
        window.QuickOpen.ShowDialog = dialog => {
            KeyPresser.ReleaseAll();
            shown++;
            return dialog.ShowModal();
        };
        await KeyPresser.PostWithControl(focused.NativeHandle, 'P', () => shown == 1);

        (await closing).Should().BeTrue();
        await Gui.WaitUntil(() => focused.HasFocus);
        shown.Should().Be(1);
        (field.SelectionStart, field.SelectionLength).Should().Be((2, 2));
        field.Value.Should().Be("some words");
    });

    [Fact]
    public Task EscapeFromTheRenameFieldGoesBackToTheTree() => WithWindow(async (window, _) => {
        var tree = window.Explorer.Tree;
        tree.SetFocus();
        var node = window.Explorer.RootNode!.Children[^1];
        tree.SelectItem(node.Item!.Value);
        window.Explorer.BeginRename(node);
        await Gui.WaitUntil(() => tree.EditControl is not null);

        await Open(window, _ => Task.CompletedTask);

        await Gui.WaitUntil(() => tree.HasFocus);
        File.Exists(node.Path).Should().BeTrue();
    });
}
