using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Serilog;
using Serilog.Events;
using WxKit;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// Hot exit and session restore: the session round trip, backups written only for the tabs changed
/// since and deleted once saved, the timer, exiting without asking, closing a window while another
/// stays open asking (Alt+F4, the close button and the system menu's Close alike), Windows ending the session, a restored unsaved tab modified with the backup's
/// text, a backup whose file went or changed since, a failed write keeping the backup before, and a
/// corrupt session set aside.
/// </summary>
/// <remarks>
/// Every session lives in the test's own folder, never in the user's <c>%LOCALAPPDATA%</c>; the
/// timer is a <see cref="ManualDelayTimer"/> the test fires.
/// </remarks>
public sealed class SessionServiceTests: IDisposable {
    /// <summary>The size the windows are shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary><c>WM_SYSCOMMAND</c> (<c>WinUser.h</c>): a command of the window menu, or of the title bar's buttons.</summary>
    private const int SystemCommand = 0x0112;

    /// <summary><c>SC_CLOSE</c> (<c>WinUser.h</c>): the system menu's Close, the title bar's close button.</summary>
    private const int CloseCommand = 0xF060;

    /// <summary>
    /// <c>WM_QUERYENDSESSION</c> (<c>WinUser.h</c>): Windows asks each top-level window whether the
    /// session may end, as the user signs out, restarts or shuts down.
    /// </summary>
    private const int QueryEndSession = 0x0011;

    /// <summary>
    /// <c>WM_ENDSESSION</c> (<c>WinUser.h</c>): Windows tells each top-level window whether the session
    /// ends, <c>wParam</c> true when it does.
    /// </summary>
    private const int EndSession = 0x0016;

    /// <summary>The test's own folder: its files, and under <c>Local</c> its session.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(SessionServiceTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly AppFolders folders;
    private readonly ILogger logger;
    private readonly CollectingSink sink;

    public SessionServiceTests() {
        Directory.CreateDirectory(Path.Combine(folder, "files"));
        // The search for .editorconfig files stops here, and nothing is tidied.
        File.WriteAllText(Path.Combine(folder, "files", ".editorconfig"), "root = true\n");
        folders = new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        (logger, sink) = CollectingSink.CreateLogger();
    }

    private string SessionFile => Path.Combine(folders.Session, SessionService.FileName);

    private string BackupsFolder => Path.Combine(folders.Session, SessionService.BackupsFolderName);

    public void Dispose() {
        if (Directory.Exists(folder)) {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A session in the test's folder, logging to the test, on a timer the test fires.</summary>
    private SessionService CreateSession() => new(folders, logger) { Timer = new ManualDelayTimer() };

    /// <summary>
    /// A main window shown at a fixed size in the background, whose questions, file dialogs and error
    /// messages fail the test unless the test answers them.
    /// </summary>
    private MainWindow CreateWindow(CapturingAnnouncer? announcer = null) {
        var window = MainWindowBuilder.Build(announcer, folders);
        window.Size = window.FromDip(WindowSize);
        window.Documents.Ask = question => throw new InvalidOperationException($"Asked: {question.Text}");
        window.ChooseSavePath = (_, name) => throw new InvalidOperationException($"Asked where to save {name}.");
        window.ShowError = message => throw new InvalidOperationException($"Told: {message}");
        window.Tabs.AskToSave = name => throw new InvalidOperationException($"Asked to save {name}.");
        window.AskToSaveWindow = names => throw new InvalidOperationException($"Asked to save {String.Join(", ", names)}.");
        // A test's window never takes the foreground, so it's never active.
        window.DiskWatcher.CanTellNow = static () => true;
        MainWindowBuilder.ShowInBackground(window);
        return window;
    }

    /// <summary>Runs <paramref name="body"/> with a session and a window it keeps, and destroys both.</summary>
    private Task WithSession(Func<SessionService, MainWindow, Task> body) => Gui.Run(async () => {
        var session = CreateSession();
        var window = CreateWindow();
        try {
            session.Attach(window);
            await body(session, window);
        } finally {
            window.Destroy();
            session.Dispose();
        }
    });

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> in the test's files folder, as UTF-8; returns its path.</summary>
    private string WriteFile(string name, string text) => WriteFile(name, Encoding.UTF8.GetBytes(text));

    private string WriteFile(string name, byte[] bytes) {
        var path = Path.Combine(folder, "files", name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Writes <paramref name="state"/> as the session file, and <paramref name="backups"/> beside it.</summary>
    private void WriteSession(SessionState state, params (string Name, string Text)[] backups) {
        Directory.CreateDirectory(BackupsFolder);
        foreach (var (name, text) in backups) {
            File.WriteAllText(Path.Combine(BackupsFolder, name), text);
        }

        File.WriteAllBytes(SessionFile, JsonSerializer.SerializeToUtf8Bytes(state, SessionJsonContext.Readable.SessionState));
    }

    /// <summary>The session file as written.</summary>
    private SessionState ReadSession() =>
        JsonSerializer.Deserialize(File.ReadAllBytes(SessionFile), SessionJsonContext.Readable.SessionState)!;

    /// <summary>The names of the backups on disk.</summary>
    private string[] BackupFiles() =>
        Directory.Exists(BackupsFolder)
            ? [.. Directory.EnumerateFiles(BackupsFolder).Select(path => Path.GetFileName(path)!)]
            : [];

    /// <summary>A session of one window with <paramref name="tabs"/>, the first current.</summary>
    private static SessionState OneWindow(params TabState[] tabs) =>
        new() { Windows = [new WindowState { Tabs = tabs, ActiveTab = 0 }] };

    /// <summary>
    /// Has <paramref name="window"/>'s files save themselves after a delay, on a timer the test fires,
    /// which it returns.
    /// </summary>
    private static ManualDelayTimer SaveAfterADelay(MainWindow window) {
        ManualDelayTimer timer = new();
        window.AutoSaver.Timer = timer;
        var current = window.Settings.Current;
        window.Settings.Update(current with { Files = current.Files with { AutoSave = AutoSaveMode.AfterDelay } });
        return timer;
    }

    /// <summary>Restores <paramref name="state"/>'s first window into a new window kept by a new session, runs <paramref name="body"/>.</summary>
    private Task WithRestored(SessionState? state, Func<SessionService, MainWindow, Task> body, CapturingAnnouncer? announcer = null) =>
        Gui.Run(async () => {
            var session = CreateSession();
            var window = CreateWindow(announcer);
            try {
                var loaded = session.Load() ?? state;
                session.Attach(window);
                if (loaded is { Windows: [var first, ..] }) {
                    await window.RestoreAsync(first);
                }

                await body(session, window);
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });

    [Fact]
    public void TheSessionFileRoundTripsEveryValue() {
        SessionState state = new() {
            Windows = [
                new WindowState {
                    Folder = @"C:\projects\stilion",
                    Geometry = "x=10&y=20&w=800&h=600&Maximized=0",
                    ExplorerVisible = true,
                    ExplorerWidth = 240,
                    BottomPaneVisible = true,
                    BottomPaneHeight = 220,
                    BottomPanePage = "notifications",
                    ActiveTab = 1,
                    RecentlyUsed = [1, 0],
                    Tabs = [
                        new TabState {
                            Path = @"C:\projects\stilion\Привет.cs",
                            CodePage = CodePage.Utf16LittleEndian,
                            ByteOrderMark = true,
                            LineEnding = LineEnding.CrLf,
                            Language = TabState.PlainTextLanguage,
                            SelectionStart = 12,
                            SelectionLength = 3,
                            FirstVisibleLine = 40,
                            Backup = "a-b.txt",
                            DiskContent = new ContentFingerprint(42, "ABCDEF"),
                            Lossy = true,
                        },
                        new TabState { UntitledName = "Untitled 2", Language = "csharp" },
                    ],
                },
            ],
        };

        var json = JsonSerializer.Serialize(state, SessionJsonContext.Readable.SessionState);
        var read = SessionService.Normalize(JsonSerializer.Deserialize(json, SessionJsonContext.Readable.SessionState)!);

        read.Should().BeEquivalentTo(state);
        json.Should().Contain("\"lineEnding\": \"CrLf\"").And.Contain("Привет.cs", "letters outside ASCII are written as they are");
    }

    [Fact]
    public void NormalizingPutsBackWhatTheFileGotWrong() {
        SessionState state = new() {
            Windows = [
                null!,
                new WindowState {
                    Folder = " ",
                    ExplorerWidth = -5,
                    BottomPaneHeight = -5,
                    BottomPanePage = " ",
                    Search = new SearchState { Text = null!, Include = null!, Exclude = null!, WholeWord = true },
                    ActiveTab = 7,
                    RecentlyUsed = [3, -1, 0, 0],
                    Tabs = [
                        null!,
                        new TabState {
                            Path = @"C:\a.txt",
                            CodePage = -1,
                            LineEnding = (LineEnding)42,
                            SelectionStart = -3,
                            SelectionLength = -1,
                            FirstVisibleLine = -2,
                            Backup = @"..\..\settings.json",
                        },
                        new TabState { Backup = "ok.txt" },
                    ],
                },
            ],
        };

        var normalized = SessionService.Normalize(state);

        var window = normalized.Windows.Should().ContainSingle().Subject;
        window.Folder.Should().BeNull();
        window.ExplorerWidth.Should().BeNull();
        window.BottomPaneHeight.Should().BeNull();
        window.BottomPanePage.Should().BeNull();
        window.Search.Should().Be(new SearchState { WholeWord = true });
        window.Tabs.Should().HaveCount(2);
        window.ActiveTab.Should().Be(1, "the last tab, when the current one isn't there");
        window.RecentlyUsed.Should().Equal(0);
        var tab = window.Tabs[0];
        tab.CodePage.Should().Be(CodePage.Utf8);
        tab.LineEnding.Should().Be(LineEnding.Lf);
        (tab.SelectionStart, tab.SelectionLength, tab.FirstVisibleLine).Should().Be((0, 0, 0));
        tab.Backup.Should().BeNull("a backup is a plain file name in the backups folder");
        window.Tabs[1].Backup.Should().Be("ok.txt");
    }

    [Theory]
    [InlineData(Int32.MinValue, null)]
    [InlineData(0, null)]
    [InlineData(1, 1)]
    [InlineData(220, 220)]
    [InlineData(40_000, null)]
    [InlineData(Int32.MaxValue, null)]
    public void NormalizingKeepsOnlyABottomPanesHeightAWindowCanHave(int height, int? expected) {
        SessionState state = new() { Windows = [new WindowState { BottomPaneHeight = height }] };

        SessionService.Normalize(state).Windows[0].BottomPaneHeight.Should().Be(expected);
    }

    [Fact]
    public Task ASessionWrittenBeforeTheBottomPaneHasItHidden() => Gui.Run(() => {
        var folderPath = Path.Combine(folder, "files");
        Directory.CreateDirectory(folders.Session);
        // As the version before wrote it: nothing of the bottom pane.
        File.WriteAllText(SessionFile, $$"""
            {
              "windows": [
                {
                  "folder": {{JsonSerializer.Serialize(folderPath)}},
                  "explorerVisible": true,
                  "explorerWidth": 240,
                  "tabs": [{ "untitledName": "Untitled 1" }],
                  "activeTab": 0,
                  "recentlyUsed": [0]
                }
              ]
            }
            """);
        using var session = CreateSession();

        var window = session.Load()!.Windows.Should().ContainSingle().Subject;

        window.Folder.Should().Be(folderPath);
        window.ExplorerWidth.Should().Be(240);
        window.Tabs.Should().ContainSingle();
        window.BottomPaneVisible.Should().BeFalse();
        window.BottomPaneHeight.Should().BeNull();
        window.BottomPanePage.Should().BeNull();
        sink.Events.Should().OnlyContain(logged => logged.Level < LogEventLevel.Warning);
    });

    [Fact]
    public Task BacksUpOnlyTheTabsChangedSinceAndDeletesTheBackupOfATabSaved() => WithSession(async (session, window) => {
        var changedPath = WriteFile("changed.txt", "one\n");
        var keptPath = WriteFile("kept.txt", "two\n");
        await window.OpenAsync(changedPath);
        var changed = window.Page;
        changed.GoToPosition(changed.Editor.LastPosition);
        changed.Editor.WriteText("more");
        await window.OpenAsync(keptPath);
        var untitled = window.Tabs.AddUntitled();
        untitled.Editor.WriteText("draft");

        await session.BackUpAsync();

        session.BackupsWritten.Should().Be(2, "the changed file and the untitled tab");
        var tabs = ReadSession().Windows.Should().ContainSingle().Subject.Tabs;
        tabs.Should().HaveCount(3);
        tabs[1].Backup.Should().BeNull("the file with no changes needs none");
        File.ReadAllText(Path.Combine(BackupsFolder, tabs[0].Backup!)).Should().Be("one\nmore");
        File.ReadAllText(Path.Combine(BackupsFolder, tabs[2].Backup!)).Should().Be("draft");
        tabs[2].UntitledName.Should().Be(untitled.UntitledName);

        await session.BackUpAsync();
        session.BackupsWritten.Should().Be(2, "nothing changed since");

        untitled.Editor.WriteText(" two");
        await session.BackUpAsync();
        session.BackupsWritten.Should().Be(3, "only the untitled tab changed");
        File.ReadAllText(Path.Combine(BackupsFolder, tabs[2].Backup!)).Should().Be("draft two");

        (await window.Documents.SaveAsync(changed)).Should().BeTrue();
        await session.BackUpAsync();
        ReadSession().Windows[0].Tabs[0].Backup.Should().BeNull();
        BackupFiles().Should().BeEquivalentTo([tabs[2].Backup], "the saved tab's backup is deleted");
    });

    [Fact]
    public Task TheTimerBacksUpEveryThirtySeconds() => WithSession(async (session, window) => {
        var timer = (ManualDelayTimer)session.Timer;
        timer.IsRunning.Should().BeTrue("it starts with the first window");
        timer.LastDelay.Should().Be(TimeSpan.FromSeconds(30));
        window.Page.Editor.WriteText("typed");

        timer.Fire().Should().BeTrue();

        await Gui.WaitUntil(() => session.BackupsWritten == 1);
        timer.IsRunning.Should().BeTrue("it starts again");
        timer.Starts.Should().Be(2);
    });

    [Fact]
    public Task RestoresTheSessionItKept() => Gui.Run(async () => {
        var folderPath = Path.Combine(folder, "files");
        var unicode = WriteFile("wide.txt", [0xFF, 0xFE, (byte)'a', 0, (byte)'\r', 0, (byte)'\n', 0, (byte)'b', 0]);
        var code = WriteFile("plain.cs", String.Join("\n", Enumerable.Range(1, 300).Select(line => $"int x{line} = {line};")) + "\n");
        var crLater = WriteFile("cr.txt", "x\ny\n");
        WindowState kept;
        var selectionStart = 0;

        var first = CreateSession();
        var window = CreateWindow();
        try {
            first.Attach(window);
            (await window.OpenFolderAsync(folderPath)).Should().BeTrue();
            window.Splitter.PaneSize = 180;
            await window.OpenFileAsync(window.Workspace!, unicode);
            await window.OpenFileAsync(window.Workspace!, code);
            var codePage = window.Page;
            codePage.ChangeLanguage(null);
            selectionStart = codePage.Lines.GetLineStart(150) + 5;
            codePage.Select(selectionStart, selectionStart + 4);
            await window.OpenFileAsync(window.Workspace!, crLater);
            window.Documents.SetLineEnding(window.Page, LineEnding.Cr);
            var untitled = window.Tabs.AddUntitled();
            untitled.Editor.WriteText("class A {}");
            untitled.ChangeLanguage(window.Grammars.FindLanguage(".cs"));
            window.Tabs.Select(codePage);
            first.Exit();
            kept = ReadSession().Windows.Should().ContainSingle().Subject;
        } finally {
            window.Destroy();
            first.Dispose();
        }

        var session = CreateSession();
        var restored = CreateWindow();
        try {
            var state = session.Load()!;
            session.Attach(restored);
            await restored.RestoreAsync(state.Windows[0]);

            restored.Workspace!.Root.Should().Be(folderPath);
            restored.Splitter.IsPaneShown.Should().BeTrue();
            restored.Splitter.PaneSize.Should().Be(180);
            restored.Tabs.Pages.Select(page => page.DocumentName)
                .Should().Equal("wide.txt", "plain.cs", "cr.txt", kept.Tabs[3].UntitledName);
            restored.Page.DocumentName.Should().Be("plain.cs", "it was current");
            restored.Tabs.RecentlyUsed.Select(page => page.DocumentName).Take(3)
                .Should().Equal("plain.cs", kept.Tabs[3].UntitledName, "cr.txt");

            var wide = restored.Tabs.Pages[0];
            wide.Document.Format.Should().Be(new TextFileFormat(CodePage.Utf16LittleEndian, true, LineEnding.CrLf));
            wide.Document.IsModified.Should().BeFalse();
            var codeRestored = restored.Tabs.Pages[1];
            codeRestored.Language.Should().BeNull("plain text was chosen by hand");
            kept.Tabs[1].Language.Should().Be(TabState.PlainTextLanguage);
            (codeRestored.Editor.SelectionStart, codeRestored.Editor.SelectionLength).Should().Be((selectionStart, 4));
            codeRestored.Viewport.FirstVisibleLine.Should().Be(kept.Tabs[1].FirstVisibleLine).And.BeGreaterThan(0);
            var cr = restored.Tabs.Pages[2];
            cr.Document.IsModified.Should().BeTrue("its line endings changed, unsaved");
            cr.Document.Format.LineEnding.Should().Be(LineEnding.Cr);
            var draft = restored.Tabs.Pages[3];
            draft.Text.Should().Be("class A {}");
            draft.Document.IsModified.Should().BeTrue();
            draft.Language!.Id.Should().Be("csharp");
            draft.Editor.CanUndo.Should().BeFalse("its undo history is empty");
            EditorTabs.LabelOf(draft).Should().StartWith("*");
        } finally {
            restored.Destroy();
            session.Dispose();
        }
    });

    [Fact]
    public Task RestoresAHiddenExplorerAtItsWidth() => Gui.Run(async () => {
        var folderPath = Path.Combine(folder, "files");
        WriteSession(new SessionState {
            Windows = [new WindowState { Folder = folderPath, ExplorerVisible = false, ExplorerWidth = 210 }],
        });

        var session = CreateSession();
        var window = CreateWindow();
        try {
            var state = session.Load()!;
            session.Attach(window);
            await window.RestoreAsync(state.Windows[0]);

            window.Workspace!.Root.Should().Be(folderPath);
            window.Splitter.IsPaneShown.Should().BeFalse();
            window.Splitter.PaneSize.Should().Be(210);
            window.Tabs.Count.Should().Be(0, "the window had no tab open");
        } finally {
            window.Destroy();
            session.Dispose();
        }
    });

    [Fact]
    public Task RestoresTheWindowsPlace() => Gui.Run(async () => {
        string geometry;
        var first = CreateWindow();
        try {
            first.Size = first.FromDip(new Size(640, 480));
            geometry = first.SaveGeometry()!.ToString();
        } finally {
            first.Destroy();
        }

        var session = CreateSession();
        var window = MainWindowBuilder.Build(folders: folders);
        try {
            session.Attach(window);
            await window.RestoreAsync(new WindowState { Geometry = geometry, Tabs = [new TabState { UntitledName = "Untitled 1" }] });

            window.Size.Should().Be(window.FromDip(new Size(640, 480)));
        } finally {
            window.Destroy();
            session.Dispose();
        }
    });

    [Fact]
    public Task ARestoredUnsavedTabIsModifiedAndHoldsTheBackupsText() {
        var path = WriteFile("notes.txt", "on disk\n");
        WriteSession(
            OneWindow(new TabState {
                Path = path,
                Backup = "w-t.txt",
                DiskContent = ContentFingerprint.Of(File.ReadAllBytes(path)),
                SelectionStart = 3,
                FirstVisibleLine = 0,
            }),
            ("w-t.txt", "unsaved\ntext")
        );

        return WithRestored(null, (session, window) => {
            var page = window.Tabs.Pages.Should().ContainSingle().Subject;
            page.Text.Should().Be("unsaved\ntext");
            page.Document.IsModified.Should().BeTrue();
            page.Document.IsDeletedFromDisk.Should().BeFalse();
            page.Editor.CanUndo.Should().BeFalse();
            page.Editor.InsertionPoint.Should().Be(3);
            window.Title.Should().StartWith("*notes.txt");
            File.ReadAllText(path).Should().Be("on disk\n", "nothing is written over the file");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task ABackupWhoseFileIsGoneRestoresAsUnsavedText() {
        var path = Path.Combine(folder, "files", "gone.txt");
        WriteSession(OneWindow(new TabState { Path = path, Backup = "w-gone.txt" }), ("w-gone.txt", "kept text"));
        CapturingAnnouncer announcer = new();

        return WithRestored(null, async (session, window) => {
            var page = window.Tabs.Pages.Should().ContainSingle().Subject;
            page.Text.Should().Be("kept text");
            page.Document.IsModified.Should().BeTrue();
            await Gui.WaitUntil(() => page.Document.IsDeletedFromDisk);
            EditorTabs.LabelOf(page).Should().Be("*gone.txt (deleted)");
            await Gui.WaitUntil(() => announcer.Announced.Any(item => item.Message.Contains("deleted on disk", StringComparison.Ordinal)));
            File.Exists(path).Should().BeFalse();
        }, announcer);
    }

    [Fact]
    public Task ABackupWhoseFileChangedSinceAsksAndNeverWritesOverIt() {
        var path = WriteFile("moved.txt", "before\n");
        var before = ContentFingerprint.Of(File.ReadAllBytes(path));
        File.WriteAllText(path, "changed by someone else\n");
        WriteSession(OneWindow(new TabState { Path = path, Backup = "w-moved.txt", DiskContent = before }), ("w-moved.txt", "mine"));
        List<string> asked = [];

        return Gui.Run(async () => {
            var session = CreateSession();
            var window = CreateWindow();
            window.Documents.Ask = question => {
                asked.Add(question.Text);
                return false;
            };
            try {
                var state = session.Load()!;
                session.Attach(window);
                await window.RestoreAsync(state.Windows[0]);

                asked.Should().ContainSingle().Which.Should().Be("moved.txt changed on disk. Reload it and lose your changes?");
                window.Page.Text.Should().Be("mine", "the user kept their changes");
                window.Page.Document.IsModified.Should().BeTrue();
                File.ReadAllText(path).Should().Be("changed by someone else\n");
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });
    }

    [Fact]
    public Task ABackupTheFileHoldsAlreadyHasNoChanges() {
        var path = WriteFile("same.txt", "line one\r\nline two\r\n");
        WriteSession(
            OneWindow(new TabState {
                Path = path,
                LineEnding = LineEnding.CrLf,
                Backup = "w-same.txt",
                DiskContent = new ContentFingerprint(1, "OLD"),
            }),
            ("w-same.txt", "line one\nline two\n")
        );

        return WithRestored(null, (session, window) => {
            window.Page.Document.IsModified.Should().BeFalse("a save ended just as the app did");
            window.Page.Document.DiskContent.Should().Be(ContentFingerprint.Of(File.ReadAllBytes(path)));
            return Task.CompletedTask;
        });
    }

    // Before its file is checked, it may have changed or gone since the backup: it saves itself only
    // once the check is done.
    [Fact]
    public Task ATabRestoredFromItsBackupSavesItselfOnlyOnceItsFileIsChecked() {
        var path = WriteFile("auto.txt", "on disk\n");
        var other = WriteFile("other.txt", "other\n");
        WriteSession(
            OneWindow(
                new TabState { Path = path, Backup = "w-auto.txt", DiskContent = ContentFingerprint.Of(File.ReadAllBytes(path)) },
                new TabState { Path = other }
            ),
            ("w-auto.txt", "unsaved\n")
        );

        return Gui.Run(async () => {
            var session = CreateSession();
            var window = CreateWindow();
            try {
                var timer = SaveAfterADelay(window);
                var state = session.Load()!;
                session.Attach(window);
                EditorPage? restored = null;

                await window.RestoreAsync(state.Windows[0], () => {
                    restored = window.Page;
                    window.AutoSaver.Due.Should().Contain(restored, "the backup's text is unsaved");
                    // As the delay passing before the other tabs and the check are done would.
                    window.AutoSaver.SaveDueAsync();
                });
                await window.AutoSaver.Saving.WaitAsync(Gui.Timeout);

                window.AutoSaver.SavesTried.Should().Be(0, "its file wasn't checked yet");
                window.AutoSaver.Due.Should().Contain(restored!);
                File.ReadAllText(path).Should().Be("on disk\n");

                timer.Fire().Should().BeTrue("a save held is tried again after another delay");
                await window.AutoSaver.Saving.WaitAsync(Gui.Timeout);
                File.ReadAllText(path).Should().Be("unsaved\n", "the file was as the session left it");
                restored!.Document.IsModified.Should().BeFalse();
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });
    }

    // The characters that couldn't be read are replacement characters in the backup too.
    [Fact]
    public Task ALossyTabRestoredFromItsBackupStillAsksBeforeSaveAndNeverSavesItself() {
        var path = WriteFile("lossy.txt", "on disk\n");
        WriteSession(
            OneWindow(new TabState {
                Path = path,
                Backup = "w-lossy.txt",
                DiskContent = ContentFingerprint.Of(File.ReadAllBytes(path)),
                Lossy = true,
            }),
            ("w-lossy.txt", "unsaved \uFFFD\n")
        );

        return Gui.Run(async () => {
            var session = CreateSession();
            var window = CreateWindow();
            try {
                var timer = SaveAfterADelay(window);
                List<string> asked = [];
                window.Documents.Ask = question => {
                    asked.Add(question.Text);
                    return false;
                };
                var state = session.Load()!;
                session.Attach(window);
                await window.RestoreAsync(state.Windows[0]);
                var page = window.Page;
                page.Document.IsLossy.Should().BeTrue();
                page.Document.IsModified.Should().BeTrue();

                timer.Fire().Should().BeTrue("the restored text is due");
                await window.AutoSaver.Saving.WaitAsync(Gui.Timeout);
                File.ReadAllText(path).Should().Be("on disk\n", "a lossy document never saves itself");
                asked.Should().BeEmpty();

                (await window.Documents.SaveAsync(page)).Should().BeFalse();
                asked.Should().ContainSingle().Which.Should().StartWith("Saving lossy.txt as ");
                File.ReadAllText(path).Should().Be("on disk\n");

                session.WriteNow().Should().BeTrue();
                ReadSession().Windows[0].Tabs[0].Lossy.Should().BeTrue("the next start asks too");
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });
    }

    // A folder that denies access hides its files from File.Exists too. Whether it lets the app in again before the next
    // session is written or after, the text comes back with a later start.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ABackupInAFolderThatDeniesAccessIsKeptAndComesBackLater(bool isUntitled, bool isBackBeforeTheWrite) {
        var path = WriteFile("denied.txt", "on disk\n");
        var name = isUntitled ? "Untitled 7" : "denied.txt";
        WriteSession(
            OneWindow(new TabState {
                Path = isUntitled ? null : path,
                UntitledName = isUntitled ? name : null,
                Backup = "w-1.txt",
                DiskContent = isUntitled ? null : ContentFingerprint.Of(File.ReadAllBytes(path)),
            }),
            ("w-1.txt", "unsaved text")
        );
        var backup = Path.Combine(BackupsFolder, "w-1.txt");
        CapturingAnnouncer announcer = new();

        await WithStarted(announcer, async (session, window, state) => {
            using (DeniedFolder denied = new(BackupsFolder)) {
                File.Exists(backup).Should().BeFalse("it can't be told from one that's gone that way");
                await window.RestoreAsync(state);
                session.IsRestoring = false;
                if (isBackBeforeTheWrite) {
                    denied.Dispose();
                }

                await session.BackUpAsync();
                ReadSession().Windows[0].Tabs.Should().ContainSingle().Which.Backup.Should().Be("w-1.txt");
            }

            announcer.Messages.Should().Equal($"Stilion couldn't read the unsaved changes to {name}. It will try again next time it starts.");
            session.Exit().Should().BeTrue();
            ReadSession().Windows[0].Tabs.Should().ContainSingle().Which.Backup.Should().Be("w-1.txt");
            File.ReadAllText(backup).Should().Be("unsaved text");
        });

        CapturingAnnouncer later = new();
        await WithStarted(later, async (_, window, state) => {
            await window.RestoreAsync(state);

            window.Page.DocumentName.Should().Be(name);
            window.Page.Text.Should().Be("unsaved text");
            window.Page.Document.IsModified.Should().BeTrue();
            later.Messages.Should().BeEmpty();
        });
    }

    // The control: there's nothing to try again, so nothing is said of it, now or at a later start.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ABackupThatIsGoneIsDroppedWithoutAWord(bool isUntitled, bool isItsFolderGone) {
        var path = WriteFile("a.txt", "on disk\n");
        WriteSession(OneWindow(new TabState {
            Path = isUntitled ? null : path,
            UntitledName = isUntitled ? "Untitled 7" : null,
            Backup = "w-1.txt",
            DiskContent = isUntitled ? null : ContentFingerprint.Of(File.ReadAllBytes(path)),
        }));
        if (isItsFolderGone) {
            Directory.Delete(BackupsFolder);
        }

        for (var start = 0; start < 2; start++) {
            CapturingAnnouncer announcer = new();
            await WithStarted(announcer, async (session, window, state) => {
                session.HasBackup("w-1.txt").Should().BeFalse();
                await window.RestoreAsync(state);
                session.IsRestoring = false;

                window.Page.Text.Should().Be(isUntitled ? "" : "on disk\n");
                window.Page.Document.IsModified.Should().BeFalse();
                announcer.Messages.Should().BeEmpty();
                session.Exit().Should().BeTrue();
                ReadSession().Windows[0].Tabs.Should().ContainSingle().Which.Backup.Should().BeNull();
            });
        }
    }

    // Held by a scanner as the app starts: the tab comes back without it, and it's never deleted.
    [Fact]
    public Task ABackupThatCantBeReadAtRestoreIsKeptAndNamedAgain() {
        var path = WriteFile("held.txt", "on disk\n");
        WriteSession(
            OneWindow(new TabState { Path = path, Backup = "w-held.txt", DiskContent = ContentFingerprint.Of(File.ReadAllBytes(path)) }),
            ("w-held.txt", "unsaved text")
        );
        var backup = Path.Combine(BackupsFolder, "w-held.txt");
        CapturingAnnouncer announcer = new();

        return Gui.Run(async () => {
            var session = CreateSession();
            var window = CreateWindow(announcer);
            try {
                var state = session.Load()!;
                session.Attach(window);
                using (new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.None)) {
                    await window.RestoreAsync(state.Windows[0]);
                }

                window.Page.Text.Should().Be("on disk\n");
                window.Page.Document.IsModified.Should().BeFalse();
                announcer.Messages.Should().Contain(
                    "Stilion couldn't read the unsaved changes to held.txt. It will try again next time it starts."
                );

                await session.BackUpAsync();
                File.ReadAllText(backup).Should().Be("unsaved text", "the unsaved text is still on disk");
                ReadSession().Windows[0].Tabs[0].Backup.Should().Be("w-held.txt", "the next start tries it again");

                // Changed since, or closed: the one unread is named by a tab of its own.
                window.Page.Editor.WriteText("new ");
                await session.BackUpAsync();
                var tabs = ReadSession().Windows[0].Tabs;
                tabs.Select(tab => tab.Path).Should().Equal(path, path);
                File.ReadAllText(Path.Combine(BackupsFolder, tabs[0].Backup!)).Should().Be("new on disk\n");
                tabs[1].Backup.Should().Be("w-held.txt");

                (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
                await session.BackUpAsync();
                var kept = ReadSession().Windows[0].Tabs.Should().ContainSingle("the tab saved would have the file first").Subject;
                kept.Backup.Should().Be("w-held.txt");
                kept.DiskContent.Should().NotBe(window.Page.Document.DiskContent, "the file changed since, so the user is asked");

                (await window.Tabs.CloseAsync(window.Page)).Should().BeTrue();
                await session.BackUpAsync();
                ReadSession().Windows[0].Tabs.Should().ContainSingle().Which.Backup.Should().Be("w-held.txt");
                File.ReadAllText(backup).Should().Be("unsaved text");
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });
    }

    [Fact]
    public Task AFileWithNoBackupIsReadAgainInTheCodePageKept() {
        var cyrillic = Encoding.GetEncoding(1251).GetBytes("Привет\n");
        var path = WriteFile("cyrillic.txt", cyrillic);
        WriteSession(OneWindow(new TabState { Path = path, CodePage = 1251 }));

        return WithRestored(null, (session, window) => {
            window.Page.Text.Should().Be("Привет\n");
            window.Page.Document.Format.CodePage.Should().Be(1251);
            window.Page.Document.IsModified.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task AFileGoneWithNoBackupIsSaidOnceAndLeftOut() {
        var kept = WriteFile("kept.txt", "here\n");
        var gone = Path.Combine(folder, "files", "gone.txt");
        WriteSession(OneWindow(new TabState { Path = gone }, new TabState { Path = kept }));
        CapturingAnnouncer announcer = new();

        return WithRestored(null, (session, window) => {
            window.Tabs.Pages.Select(page => page.DocumentName).Should().Equal("kept.txt");
            announcer.Announced.Should().ContainSingle(item => item.Message.Contains(gone, StringComparison.Ordinal))
                .Which.Message.Should().Be($"Stilion couldn't reopen {gone}: it isn't there anymore.");
            return Task.CompletedTask;
        }, announcer);
    }

    [Fact]
    public Task AFileThatCantBeLookedAtWithNoBackupIsNeverSaidToBeGone() {
        var kept = WriteFile("kept.txt", "here\n");
        Directory.CreateDirectory(Path.Combine(folder, "files", "barred"));
        var barred = WriteFile(Path.Combine("barred", "barred.txt"), "barred\n");
        WriteSession(OneWindow(new TabState { Path = barred }, new TabState { Path = kept }));
        CapturingAnnouncer announcer = new();

        return WithStarted(announcer, async (_, window, state) => {
            using (new DeniedFolder(Path.GetDirectoryName(barred)!)) {
                await window.RestoreAsync(state);
            }

            NamesOf(window).Should().Equal("kept.txt");
            announcer.Messages.Should().Equal($"Stilion couldn't reopen {barred}. The log has the details.");
        });
    }

    /// <summary>
    /// Restores <paramref name="state"/>'s first window into a new window kept by a new session, the
    /// window to be shown once its current tab is back; <paramref name="currentRestored"/> runs then,
    /// and <paramref name="body"/> after every tab is back.
    /// </summary>
    private Task WithRestoredInSteps(SessionState state, Action<MainWindow> currentRestored, Action<MainWindow> body) =>
        Gui.Run(async () => {
            WriteSession(state);
            var session = CreateSession();
            var window = CreateWindow();
            try {
                var loaded = session.Load()!;
                session.Attach(window);
                await window.RestoreAsync(loaded.Windows[0], () => currentRestored(window));
                body(window);
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });

    // The window shows once its current tab is back; each other tab, a file read and colored, comes
    // back behind it, at its place, neither made current nor given the focus.
    [Fact]
    public Task RestoresTheCurrentTabFirstAndTheOthersBehindIt() {
        var a = WriteFile("a.txt", "first\n");
        var b = WriteFile("b.cs", "class B {}\n");
        var c = WriteFile("c.txt", "third\n");
        SessionState state = new() {
            Windows = [
                new WindowState {
                    Tabs = [
                        new TabState { Path = a },
                        new TabState { Path = b },
                        new TabState { UntitledName = "Untitled 1", Backup = "w-u.txt" },
                        new TabState { Path = c },
                    ],
                    ActiveTab = 1,
                    RecentlyUsed = [1, 3, 0, 2],
                },
            ],
        };
        Directory.CreateDirectory(BackupsFolder);
        File.WriteAllText(Path.Combine(BackupsFolder, "w-u.txt"), "draft");
        List<string[]> shown = [];

        return WithRestoredInSteps(
            state,
            window => {
                shown.Add([.. window.Tabs.Pages.Select(page => page.DocumentName)]);
                window.Page.DocumentName.Should().Be("b.cs");
                window.Page.Text.Should().Be("class B {}\n");
                Window.FindFocus().Should().BeSameAs(window.Page.Editor);
                window.Title.Should().StartWith("b.cs");
            },
            window => {
                shown.Should().ContainSingle().Which.Should().Equal(["b.cs"], "the window showed with the current tab alone");
                window.Tabs.Pages.Select(page => page.DocumentName).Should().Equal("a.txt", "b.cs", "Untitled 1", "c.txt");
                Enumerable.Range(0, window.Tabs.Book.Pages.Count).Select(window.Tabs.Book.GetPageText)
                    .Should().Equal("a.txt", "b.cs", "*Untitled 1", "c.txt");
                window.Page.DocumentName.Should().Be("b.cs", "it stays current");
                Window.FindFocus().Should().BeSameAs(window.Page.Editor, "no tab restored behind it took the focus");
                window.Tabs.RecentlyUsed.Select(page => page.DocumentName).Should().Equal("b.cs", "c.txt", "a.txt", "Untitled 1");
                window.Tabs.Pages[0].Text.Should().Be("first\n");
                var draft = window.Tabs.Pages[2];
                draft.Text.Should().Be("draft");
                draft.Document.IsModified.Should().BeTrue();
                window.Tabs.Pages[3].Text.Should().Be("third\n");
            }
        );
    }

    // Once the window is shown, the current tab is the user's: a tab opened meanwhile stays current,
    // and the tabs still coming back go in at their places before it.
    [Fact]
    public Task ATabTheUserOpensWhileTheOthersComeBackStaysCurrent() {
        var a = WriteFile("a.txt", "first\n");
        var b = WriteFile("b.txt", "second\n");
        var c = WriteFile("c.txt", "third\n");
        EditorPage? opened = null;

        return WithRestoredInSteps(
            new SessionState {
                Windows = [
                    new WindowState { Tabs = [new TabState { Path = a }, new TabState { Path = b }, new TabState { Path = c }], ActiveTab = 1 },
                ],
            },
            window => opened = window.Tabs.AddUntitled(),
            window => {
                window.Tabs.Pages.Select(page => page.DocumentName).Should().Equal("a.txt", "b.txt", "c.txt", "Untitled 1");
                window.Tabs.Current.Should().BeSameAs(opened);
                Window.FindFocus().Should().BeSameAs(opened!.Editor);
            }
        );
    }

    // A current tab that can't come back leaves the window to show once every other tab is back, as
    // without steps.
    [Fact]
    public Task ACurrentTabThatCannotComeBackShowsTheWindowAfterTheOthers() {
        var a = WriteFile("a.txt", "first\n");
        var gone = Path.Combine(folder, "files", "gone.txt");
        var c = WriteFile("c.txt", "third\n");
        List<string[]> shown = [];

        return WithRestoredInSteps(
            new SessionState {
                Windows = [
                    new WindowState { Tabs = [new TabState { Path = a }, new TabState { Path = gone }, new TabState { Path = c }], ActiveTab = 1 },
                ],
            },
            window => shown.Add([.. window.Tabs.Pages.Select(page => page.DocumentName)]),
            window => {
                shown.Should().ContainSingle().Which.Should().Equal(["a.txt", "c.txt"]);
                window.Tabs.Pages.Select(page => page.DocumentName).Should().Equal("a.txt", "c.txt");
            }
        );
    }

    /// <summary>
    /// Restores <paramref name="state"/> in a window that asks before it opens a file over 100 bytes, calling
    /// <paramref name="shown"/> as the window is shown and <paramref name="beforeLarge"/> once all but the larger files are back.
    /// </summary>
    private Task WithLargeFiles(
        SessionState state,
        Action<MainWindow> shown,
        Action<MainWindow, SessionService> beforeLarge,
        Action<MainWindow, CapturingAnnouncer> after
    ) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var session = CreateSession();
        // It fails on a question.
        var window = CreateWindow(announcer);
        window.Documents.UnaskedFileBytes = 100;
        window.Documents.PiecewiseLength = 100;
        try {
            session.IsRestoring = true;
            session.Attach(window);
            session.ExpectRestore(window, state.Windows[0]);
            await window.RestoreAsync(state.Windows[0], () => shown(window), () => {
                beforeLarge(window, session);
                return Task.CompletedTask;
            });
            after(window, announcer);
        } finally {
            session.IsRestoring = false;
            window.Destroy();
            session.Dispose();
        }
    });

    private static string[] NamesOf(MainWindow window) => [.. window.Tabs.Pages.Select(page => page.DocumentName)];

    // The user agreed to its size once. Neither the window nor the other tabs wait for it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ALargeFileComesBackLastWithoutAQuestion(bool isTyping) {
        var a = WriteFile("a.txt", "first\n");
        var large = WriteFile("large.sql", new string('x', 500));
        var c = WriteFile("c.txt", "third\n");
        SessionState state = new() {
            Windows = [
                new WindowState {
                    Tabs = [
                        new TabState { Path = a },
                        new TabState { Path = large, SelectionStart = 300, SelectionLength = 5 },
                        new TabState { Path = c },
                    ],
                    ActiveTab = 1,
                    RecentlyUsed = [1, 2, 0],
                },
            ],
        };
        var shownCount = 0;

        return WithLargeFiles(
            state,
            window => {
                shownCount++;
                NamesOf(window).Should().Equal(["Untitled 1"], "the window shows at once");
            },
            (window, _) => {
                NamesOf(window).Should().Equal("a.txt", "c.txt", "Untitled 1");
                window.Page.DocumentName.Should().Be("Untitled 1");
                window.Page.Editor.HasFocus.Should().BeTrue();
                if (isTyping) {
                    window.Page.Editor.WriteText("mine");
                }
            },
            (window, announcer) => {
                shownCount.Should().Be(1);
                announcer.Messages.Should().Equal("Opening large.sql.");
                window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
                if (isTyping) {
                    NamesOf(window).Should().Equal("a.txt", "large.sql", "c.txt", "Untitled 1");
                    window.Page.Text.Should().Be("mine", "it isn't taken away, nor left");
                } else {
                    NamesOf(window).Should().Equal("a.txt", "large.sql", "c.txt");
                    window.Page.DocumentName.Should().Be("large.sql", "it was the current one, and the user waited in the blank tab");
                    window.Page.Editor.HasFocus.Should().BeTrue();
                }

                var page = window.Tabs.Pages[1];
                page.Text.Should().Be(new string('x', 500));
                page.Editor.SelectionStart.Should().Be(300);
                page.Editor.IsModified.Should().BeFalse();
            }
        );
    }

    [Fact]
    public Task ALargeFileThatWasntCurrentComesBackBehindSilently() {
        var a = WriteFile("a.txt", "first\n");
        var large = WriteFile("large.sql", new string('x', 500));
        SessionState state = new() {
            Windows = [new WindowState { Tabs = [new TabState { Path = large }, new TabState { Path = a }], ActiveTab = 1 }],
        };

        return WithLargeFiles(
            state,
            window => NamesOf(window).Should().Equal("a.txt"),
            (window, _) => NamesOf(window).Should().Equal("a.txt"),
            (window, announcer) => {
                NamesOf(window).Should().Equal("large.sql", "a.txt");
                window.Page.DocumentName.Should().Be("a.txt");
                window.Page.Editor.HasFocus.Should().BeTrue();
                announcer.Messages.Should().BeEmpty();
            }
        );
    }

    [Fact]
    public Task ExitingBeforeALargeFileIsBackKeepsItAndWhatWasTypedMeanwhile() {
        var large = WriteFile("large.sql", new string('x', 500));
        SessionState state = new() { Windows = [new WindowState { Tabs = [new TabState { Path = large }], ActiveTab = 0 }] };

        return WithLargeFiles(
            state,
            static _ => { },
            (window, session) => {
                window.Page.Editor.WriteText("mine");
                session.WriteNow().Should().BeTrue();

                var kept = ReadSession().Windows.Should().ContainSingle().Subject;
                kept.Tabs.Select(tab => tab.Path ?? tab.UntitledName).Should().Equal(large, "Untitled 1");
                File.ReadAllText(Path.Combine(BackupsFolder, kept.Tabs[1].Backup!)).Should().Be("mine");
            },
            static (_, _) => { }
        );
    }

    // Nobody is there to ask, so a file alone is left closed; unsaved changes come back whatever they cost.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task WithTooLittleMemoryALargeFileStaysClosedUnlessItHasUnsavedChanges(bool hasBackup) {
        var large = WriteFile("large.sql", new string('x', 500));
        SessionState state = new() {
            Windows = [
                new WindowState {
                    Tabs = [new TabState { Path = large, Backup = hasBackup ? "w-large.txt" : null, DiskContent = ContentFingerprint.Of(File.ReadAllBytes(large)) }],
                    ActiveTab = 0,
                },
            ],
        };
        WriteSession(state, ("w-large.txt", new string('y', 600)));

        return WithLargeFiles(
            state,
            window => window.Documents.ReadFreeMemory = static () => 1,
            static (_, _) => { },
            (window, announcer) => {
                if (hasBackup) {
                    window.Page.Text.Should().Be(new string('y', 600));
                    window.Page.Document.IsModified.Should().BeTrue();
                } else {
                    NamesOf(window).Should().Equal("Untitled 1");
                    announcer.Messages[^1].Should().StartWith("Stilion couldn't reopen ")
                        .And.EndWith("large.sql: it's too large, or too little memory is free.");
                }
            }
        );
    }

    /// <summary>Runs <paramref name="body"/> with a session as the app starts, its window, and the first window it kept.</summary>
    private Task WithStarted(
        CapturingAnnouncer announcer,
        Func<SessionService, MainWindow, WindowState, Task> body
    ) => Gui.Run(async () => {
        var session = CreateSession();
        var window = CreateWindow(announcer);
        try {
            var state = session.Load()!.Windows[0];
            session.IsRestoring = true;
            session.Attach(window);
            session.ExpectRestore(window, state);
            await body(session, window, state);
        } finally {
            session.IsRestoring = false;
            if (!window.IsDisposed) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    // The backup is said to be tried again, so the session must name it: in the background, exiting, and in the start after.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task UnsavedChangesTheMemoryDoesntDoForComeBackWithTheNextStart(bool isUntitled, bool isInPieces) {
        var path = WriteFile("dump.sql", "on disk\n");
        var a = WriteFile("a.txt", "first\n");
        var text = new string('y', 600);
        var name = isUntitled ? "Untitled 7" : "dump.sql";
        WriteSession(
            OneWindow(
                new TabState {
                    Path = isUntitled ? null : path,
                    UntitledName = isUntitled ? name : null,
                    Backup = "w-1.txt",
                    DiskContent = isUntitled ? null : ContentFingerprint.Of(File.ReadAllBytes(path)),
                },
                new TabState { Path = a }
            ),
            ("w-1.txt", text)
        );
        CapturingAnnouncer announcer = new();

        await WithStarted(announcer, async (session, window, state) => {
            window.Documents.PiecewiseLength = isInPieces ? 100 : Int32.MaxValue;
            var isFirst = true;
            window.Tabs.BeforePiece = () => {
                if (isFirst) {
                    isFirst = false;
                    throw new OutOfMemoryException();
                }
            };

            await window.RestoreAsync(state);
            session.IsRestoring = false;

            NamesOf(window).Should().NotContain(name).And.Contain("a.txt");
            announcer.Messages.Should().Equal($"Stilion couldn't read the unsaved changes to {name}. It will try again next time it starts.");
            foreach (var write in new Func<Task>[] { session.BackUpAsync, session.BackUpAsync, () => Task.FromResult(session.Exit()) }) {
                await write();
                var tab = ReadSession().Windows[0].Tabs.Should().ContainSingle(item => item.Backup == "w-1.txt").Subject;
                (tab.Path ?? tab.UntitledName).Should().Be(isUntitled ? name : path);
                File.ReadAllText(Path.Combine(BackupsFolder, "w-1.txt")).Should().Be(text);
            }
        });

        await WithStarted(new CapturingAnnouncer(), async (_, window, state) => {
            await window.RestoreAsync(state);

            var page = window.Tabs.Pages.Should().ContainSingle(item => item.DocumentName == name).Subject;
            page.Text.Should().Be(text);
            page.Document.IsModified.Should().BeTrue();
        });
    }

    // Neither can be read: the file isn't there anymore, and another program has the backup.
    [Fact]
    public Task ABackupThatCantBeReadIsKeptWhenItsFileIsGone() {
        WriteSession(
            OneWindow(new TabState { Path = Path.Combine(folder, "files", "gone.txt"), Backup = "w-gone.txt" }),
            ("w-gone.txt", "unsaved text")
        );
        CapturingAnnouncer announcer = new();

        return WithStarted(announcer, async (session, window, state) => {
            using (new FileStream(Path.Combine(BackupsFolder, "w-gone.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) {
                await window.RestoreAsync(state);
            }

            session.IsRestoring = false;
            await session.BackUpAsync();

            announcer.Messages.Should().ContainSingle().Which.Should().StartWith("Stilion couldn't read the unsaved changes to gone.txt.");
            ReadSession().Windows[0].Tabs.Should().ContainSingle(tab => tab.Backup == "w-gone.txt");
            File.ReadAllText(Path.Combine(BackupsFolder, "w-gone.txt")).Should().Be("unsaved text");
        });
    }

    // A crash leaves the session as it is on the disk then.
    [Fact]
    public Task WhileALargeFileIsStillToComeTheSessionNamesItsUnsavedChanges() {
        var large = WriteFile("large.sql", new string('x', 500));
        SessionState state = new() {
            Windows = [new WindowState { Tabs = [new TabState { Path = large, Backup = "w-large.txt" }], ActiveTab = 0 }],
        };
        WriteSession(state, ("w-large.txt", new string('y', 600)));
        var before = File.ReadAllBytes(SessionFile);

        void ShouldNameIt() {
            ReadSession().Windows[0].Tabs[0].Backup.Should().Be("w-large.txt");
            File.ReadAllText(Path.Combine(BackupsFolder, "w-large.txt")).Should().Be(new string('y', 600));
        }

        return WithLargeFiles(
            state,
            static _ => { },
            (window, session) => {
                window.Page.Editor.WriteText("mine");
                ((ManualDelayTimer)session.Timer).Fire();
                File.ReadAllBytes(SessionFile).Should().Equal(before);

                // Exiting, as Windows does.
                session.WriteNow().Should().BeTrue();
                ShouldNameIt();
            },
            (_, _) => ShouldNameIt()
        );
    }

    // Closing one window of several asks about the tabs that are there, not about those still to come, even while their
    // backups can't be reached.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AWindowClosedBeforeItsUnsavedChangesAreBackLeavesThemToAnother(bool isDenied) {
        var large = WriteFile("large.sql", new string('x', 500));
        var a = WriteFile("a.txt", "first\n");
        WriteSession(
            new SessionState {
                Windows = [
                    new WindowState { Tabs = [new TabState { Path = large, Backup = "w-large.txt" }], ActiveTab = 0 },
                    new WindowState { Tabs = [new TabState { Path = a }], ActiveTab = 0 },
                ],
            },
            ("w-large.txt", new string('y', 600))
        );

        return WithStarted(new CapturingAnnouncer(), async (session, window, state) => {
            var other = CreateWindow();
            try {
                session.Attach(other);
                await other.OpenAsync(a);
                window.Documents.UnaskedFileBytes = 100;

                await window.RestoreAsync(state, static () => { }, async () => {
                    using (isDenied ? new DeniedFolder(BackupsFolder) : null) {
                        window.Close();
                        await Gui.WaitUntil(() => window.IsDisposed);
                    }
                });
                session.IsRestoring = false;
                await session.BackUpAsync();

                var kept = ReadSession().Windows.Should().ContainSingle().Subject;
                kept.Tabs.Select(tab => tab.Path).Should().Equal(a, large);
                kept.Tabs[1].Backup.Should().Be("w-large.txt");
                kept.ActiveTab.Should().Be(0);
                File.ReadAllText(Path.Combine(BackupsFolder, "w-large.txt")).Should().Be(new string('y', 600));
            } finally {
                other.Destroy();
            }
        });
    }

    // It takes a while to come back, and the user may open the file itself first: the changes aren't lost.
    [Fact]
    public Task ALargeFileOpenedBeforeItsUnsavedChangesAreBackKeepsThemForLater() {
        var large = WriteFile("large.sql", new string('x', 500));
        SessionState state = new() {
            Windows = [new WindowState { Tabs = [new TabState { Path = large, Backup = "w-large.txt" }], ActiveTab = 0 }],
        };
        WriteSession(state, ("w-large.txt", new string('y', 600)));

        return Gui.Run(async () => {
            var session = CreateSession();
            CapturingAnnouncer announcer = new();
            var window = CreateWindow(announcer);
            window.Documents.UnaskedFileBytes = 100;
            window.Documents.Ask = static _ => true;
            try {
                var loaded = session.Load()!;
                session.Attach(window);
                await window.RestoreAsync(loaded.Windows[0], static () => { }, async () => {
                    await window.OpenAsync(large);
                    window.Page.GoToPosition(7);
                });

                window.Page.Text.Should().Be(new string('x', 500));
                window.Page.Editor.InsertionPoint.Should().Be(7, "the user is at work there");
                window.Tabs.Count.Should().Be(1);
                announcer.Messages[^1].Should().Be("Stilion couldn't read the unsaved changes to large.sql. It will try again next time it starts.");
                session.WriteNow().Should().BeTrue();
                ReadSession().Windows[0].Tabs[0].Backup.Should().Be("w-large.txt");
                File.ReadAllText(Path.Combine(BackupsFolder, "w-large.txt")).Should().Be(new string('y', 600));
            } finally {
                window.Destroy();
                session.Dispose();
            }
        });
    }

    // Alt+F4 on the window just shown, while the tabs behind its current one still come back: the
    // session written keeps them, at their places, with their backups.
    [Fact]
    public Task ExitingWhileTabsStillComeBackKeepsThemWithTheirBackups() => Gui.Run(async () => {
        var a = WriteFile("a.txt", "first\n");
        var b = WriteFile("b.txt", "second\n");
        WriteSession(
            new SessionState {
                Windows = [
                    new WindowState {
                        Tabs = [
                            new TabState { Path = a },
                            new TabState { Path = b },
                            new TabState { UntitledName = "Untitled 1", Backup = "w-u.txt" },
                        ],
                        ActiveTab = 1,
                        RecentlyUsed = [1, 2, 0],
                    },
                ],
            },
            ("w-u.txt", "draft")
        );
        var session = CreateSession();
        var window = CreateWindow();
        SessionState? written = null;
        try {
            var loaded = session.Load()!;
            session.IsRestoring = true;
            session.Attach(window);
            session.ExpectRestore(window, loaded.Windows[0]);
            await window.RestoreAsync(loaded.Windows[0], () => {
                // As closing the last window does.
                session.Exit();
                written = ReadSession();
            });
        } finally {
            session.IsRestoring = false;
            window.Destroy();
            session.Dispose();
        }

        var kept = written!.Windows.Should().ContainSingle().Subject;
        kept.Tabs.Select(tab => tab.Path ?? tab.UntitledName).Should().Equal(a, b, "Untitled 1");
        kept.Tabs[2].Backup.Should().Be("w-u.txt", "the tab not back yet keeps its backup");
        kept.ActiveTab.Should().Be(1);
        kept.RecentlyUsed.Should().Equal(1, 2, 0);
        File.ReadAllText(Path.Combine(BackupsFolder, "w-u.txt")).Should().Be("draft");
    });

    // File, Exit before the second window's restore has begun: it's written as the session kept it.
    [Fact]
    public Task AWindowNotRestoredYetIsWrittenAsTheSessionKeptIt() => Gui.Run(async () => {
        var a = WriteFile("a.txt", "first\n");
        var c = WriteFile("c.txt", "third\n");
        WriteSession(
            new SessionState {
                Windows = [
                    new WindowState { Tabs = [new TabState { Path = a }], ActiveTab = 0 },
                    new WindowState {
                        Folder = Path.Combine(folder, "files"),
                        Tabs = [new TabState { Path = c }, new TabState { UntitledName = "Untitled 2", Backup = "w2-u.txt" }],
                        ActiveTab = 1,
                        RecentlyUsed = [1, 0],
                    },
                ],
            },
            ("w2-u.txt", "second draft")
        );
        var session = CreateSession();
        var first = CreateWindow();
        var second = CreateWindow();
        try {
            var loaded = session.Load()!;
            session.IsRestoring = true;
            session.Attach(first);
            session.Attach(second);
            session.ExpectRestore(first, loaded.Windows[0]);
            session.ExpectRestore(second, loaded.Windows[1]);
            await first.RestoreAsync(loaded.Windows[0]);

            await session.ExitAllAsync();

            await Gui.WaitUntil(() => first.IsDisposed && second.IsDisposed);
            var windows = ReadSession().Windows;
            windows.Should().HaveCount(2);
            windows[0].Tabs.Select(tab => tab.Path).Should().Equal(a);
            var kept = windows[1];
            kept.Folder.Should().Be(Path.Combine(folder, "files"));
            kept.Tabs.Select(tab => tab.Path ?? tab.UntitledName).Should().Equal(c, "Untitled 2");
            kept.Tabs[1].Backup.Should().Be("w2-u.txt");
            kept.ActiveTab.Should().Be(1);
            kept.RecentlyUsed.Should().Equal(1, 0);
            File.ReadAllText(Path.Combine(BackupsFolder, "w2-u.txt")).Should().Be("second draft");
        } finally {
            session.IsRestoring = false;
            session.Dispose();
        }
    });

    // Two tabs of one file in a session, as Save As over an open file once made: the first holds it
    // with its own backup, and the second's waits for a start that finds the file on no tab.
    [Fact]
    public Task AFileTheSessionNamesTwiceComesBackOnceWithTheFirstTabsBackup() {
        var path = WriteFile("twice.txt", "on disk\n");
        var fingerprint = ContentFingerprint.Of(File.ReadAllBytes(path));
        WriteSession(
            OneWindow(
                new TabState { Path = path, Backup = "w-1.txt", DiskContent = fingerprint },
                new TabState { Path = path, Backup = "w-2.txt", DiskContent = fingerprint }
            ),
            ("w-1.txt", "first text"),
            ("w-2.txt", "second text")
        );

        return WithRestored(null, async (session, window) => {
            var page = window.Tabs.Pages.Should().ContainSingle().Subject;
            page.Text.Should().Be("first text");

            await session.BackUpAsync();

            ReadSession().Windows[0].Tabs.Select(tab => tab.Backup).Should().Equal("w-1.txt", "w-2.txt");
            File.ReadAllText(Path.Combine(BackupsFolder, "w-1.txt")).Should().Be("first text");
            File.ReadAllText(Path.Combine(BackupsFolder, "w-2.txt")).Should().Be("second text");
        });
    }

    [Fact]
    public Task WhileRestoringNothingIsBackedUpAndNoBackupIsDeleted() => Gui.Run(async () => {
        WriteSession(OneWindow(new TabState { UntitledName = "Untitled 1", Backup = "w-a.txt" }), ("w-a.txt", "not yet restored"));
        var session = CreateSession();
        var window = CreateWindow();
        try {
            session.Load();
            session.Attach(window);
            session.IsRestoring = true;
            window.Page.Editor.WriteText("typed");

            await session.BackUpAsync();
            session.BackupsWritten.Should().Be(0, "nothing is backed up in the background while restoring");

            // As Windows ending the session meanwhile would.
            session.WriteNow();
            File.ReadAllText(Path.Combine(BackupsFolder, "w-a.txt")).Should().Be("not yet restored");
        } finally {
            window.Destroy();
            session.Dispose();
        }
    });

    [Fact]
    public Task ExitingWritesEveryBackupAtOnceAndNothingAfter() => WithSession(async (session, window) => {
        window.Page.Editor.WriteText("unsaved");

        session.Exit();

        session.IsExiting.Should().BeTrue();
        var tab = ReadSession().Windows.Should().ContainSingle().Subject.Tabs.Should().ContainSingle().Subject;
        File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("unsaved");
        ((ManualDelayTimer)session.Timer).IsRunning.Should().BeFalse();

        window.Page.Editor.WriteText(" more");
        await session.BackUpAsync();
        File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("unsaved", "nothing is written after exiting");
    });

    [Fact]
    public Task ClosingTheLastWindowBacksUpWithoutAsking() => Gui.Run(async () => {
        var session = CreateSession();
        var window = CreateWindow();
        try {
            session.Attach(window);
            window.Page.Editor.WriteText("kept for later");

            window.Close();
            await Gui.WaitUntil(() => window.IsDisposed);

            var tab = ReadSession().Windows.Should().ContainSingle().Subject.Tabs.Should().ContainSingle().Subject;
            File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("kept for later");
            session.IsExiting.Should().BeTrue();
        } finally {
            session.Dispose();
        }
    });

    [Fact]
    public Task ClosingAWindowWhileAnotherStaysOpenAsks() => Gui.Run(async () => {
        var session = CreateSession();
        var staying = CreateWindow();
        var closing = CreateWindow();
        try {
            session.Attach(staying);
            session.Attach(closing);
            closing.Page.Editor.WriteText("first");
            List<IReadOnlyList<string>> asked = [];
            var answer = SaveChangesAnswer.Cancel;
            closing.AskToSaveWindow = names => {
                asked.Add(names);
                return answer;
            };
            await session.BackUpAsync();
            var backup = ReadSession().Windows[1].Tabs[0].Backup;
            backup.Should().NotBeNull();

            // Vetoed until the user answers.
            closing.Close();
            await Gui.WaitUntil(() => asked.Count == 1);
            await FlushPosted();
            closing.IsDisposed.Should().BeFalse("Cancel keeps it open");
            asked[0].Should().Equal(closing.Page.DocumentName);

            answer = SaveChangesAnswer.DontSave;
            closing.Close();
            await Gui.WaitUntil(() => closing.IsDisposed);
            asked.Should().HaveCount(2);
            session.IsExiting.Should().BeFalse();

            await Gui.WaitUntil(() => session.Windows.Count == 1);
            await session.BackUpAsync();
            ReadSession().Windows.Should().ContainSingle("the closed window's session isn't kept");
            File.Exists(Path.Combine(BackupsFolder, backup!)).Should().BeFalse("its backup goes with it");
        } finally {
            staying.Destroy();
            if (!closing.IsDisposed) {
                closing.Destroy();
            }

            session.Dispose();
        }
    });

    // Alt+F4 closes the window it's pressed in, as everywhere in Windows: the user's decision. Posted
    // to the editor as the keyboard's, it reaches the frame's accelerators, File, Close Window's.
    [Fact]
    public Task AltF4InTheLastWindowExitsWithHotExit() => Gui.Run(async () => {
        var session = CreateSession();
        var window = CreateWindow();
        try {
            session.Attach(window);
            window.Page.Editor.WriteText("kept by Alt+F4");

            await KeyPresser.PostWithAlt(window.Page.Editor.NativeHandle, KeyPresser.F4, () => window.IsDisposed);

            session.IsExiting.Should().BeTrue();
            var tab = ReadSession().Windows.Should().ContainSingle().Subject.Tabs.Should().ContainSingle().Subject;
            File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("kept by Alt+F4");
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    // The real question, Windows' own dialog, which Escape closes as Cancel.
    [Fact]
    public Task AltF4InOneWindowOfTwoAsksAndEscapeKeepsBoth() => Gui.Run(async () => {
        var session = CreateSession();
        var staying = CreateWindow();
        var closing = CreateWindow();
        try {
            session.Attach(staying);
            session.Attach(closing);
            closing.Page.Editor.WriteText("not saved");
            var asked = 0;
            closing.AskToSaveWindow = names => {
                asked++;
                // Alt is up by the time the user answers.
                KeyPresser.ReleaseAll();
                return SaveChangesDialog.AskForWindow(closing, names);
            };
            var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5));

            await KeyPresser.PostWithAlt(closing.Page.Editor.NativeHandle, KeyPresser.F4, () => asked == 1);

            (await escape).Should().BeTrue("the question was shown");
            await FlushPosted();
            closing.IsDisposed.Should().BeFalse("Escape is Cancel");
            staying.IsDisposed.Should().BeFalse("Alt+F4 closes only the window it's pressed in");
            session.IsExiting.Should().BeFalse();
            closing.Page.Editor.Value.Should().Be("not saved");
            asked.Should().Be(1);
        } finally {
            staying.Destroy();
            if (!closing.IsDisposed) {
                closing.Destroy();
            }

            session.Dispose();
        }
    });

    // The title bar's close button and the system menu's Close both send WM_SYSCOMMAND SC_CLOSE,
    // which closes as Alt+F4 does.
    [Fact]
    public Task TheCloseButtonAndTheSystemMenusCloseCloseAsAltF4Does() => Gui.Run(async () => {
        var session = CreateSession();
        var staying = CreateWindow();
        var closing = CreateWindow();
        try {
            session.Attach(staying);
            session.Attach(closing);
            closing.Page.Editor.WriteText("not saved");
            var asked = 0;
            var answer = SaveChangesAnswer.Cancel;
            closing.AskToSaveWindow = _ => {
                asked++;
                return answer;
            };

            NativeMethods.SendMessage(closing.NativeHandle, SystemCommand, CloseCommand, 0);
            await Gui.WaitUntil(() => asked == 1);
            await FlushPosted();
            closing.IsDisposed.Should().BeFalse("Cancel keeps it open");

            answer = SaveChangesAnswer.DontSave;
            NativeMethods.SendMessage(closing.NativeHandle, SystemCommand, CloseCommand, 0);
            await Gui.WaitUntil(() => closing.IsDisposed);
            session.IsExiting.Should().BeFalse();
            await Gui.WaitUntil(() => session.Windows.Count == 1);

            staying.Page.Editor.WriteText("kept");
            NativeMethods.SendMessage(staying.NativeHandle, SystemCommand, CloseCommand, 0);
            await Gui.WaitUntil(() => staying.IsDisposed);
            session.IsExiting.Should().BeTrue("the last window exits with hot exit");
            var tab = ReadSession().Windows.Should().ContainSingle().Subject.Tabs.Should().ContainSingle().Subject;
            File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("kept");
        } finally {
            if (!staying.IsDisposed) {
                staying.Destroy();
            }

            if (!closing.IsDisposed) {
                closing.Destroy();
            }

            session.Dispose();
        }
    });

    [Fact]
    public Task SaveAllSavesTheWindowsTabsBeforeItCloses() => Gui.Run(async () => {
        var path = WriteFile("save-me.txt", "a");
        var session = CreateSession();
        var staying = CreateWindow();
        var closing = CreateWindow();
        try {
            session.Attach(staying);
            session.Attach(closing);
            await closing.OpenAsync(path);
            closing.Page.GoToPosition(1);
            closing.Page.Editor.WriteText("b");
            closing.AskToSaveWindow = _ => SaveChangesAnswer.Save;

            (await closing.ConfirmCloseAsync()).Should().BeTrue();

            await Gui.WaitUntil(() => closing.IsDisposed);
            File.ReadAllText(path).Should().Be("ab");
        } finally {
            staying.Destroy();
            if (!closing.IsDisposed) {
                closing.Destroy();
            }

            session.Dispose();
        }
    });

    [Fact]
    public Task FileExitClosesEveryWindowWithoutAsking() => Gui.Run(async () => {
        var session = CreateSession();
        var first = CreateWindow();
        var second = CreateWindow();
        try {
            session.Attach(first);
            session.Attach(second);
            first.Page.Editor.WriteText("one");
            second.Page.Editor.WriteText("two");

            first.Commands.Find(CommandId.Exit)!.Shortcut.Should().BeNull("Alt+F4 is Close Window's, the user's decision");

            first.ProcessCommand((int)CommandId.Exit).Should().BeTrue();

            await Gui.WaitUntil(() => first.IsDisposed && second.IsDisposed);
            var windows = ReadSession().Windows;
            windows.Should().HaveCount(2);
            windows.Select(window => File.ReadAllText(Path.Combine(BackupsFolder, window.Tabs[0].Backup!)))
                .Should().Equal("one", "two");
        } finally {
            session.Dispose();
        }
    });

    [Fact]
    public Task NewWindowsAreKeptToo() => WithSession(async (session, window) => {
        MainWindow? opened = null;
        window.ShowNewWindow = another => {
            opened = another;
            another.ShowWithoutActivating();
        };
        try {
            window.ProcessCommand((int)CommandId.NewWindow).Should().BeTrue();

            opened.Should().NotBeNull();
            opened!.Session.Should().BeSameAs(session);
            session.Windows.Should().Equal(window, opened);
            await Task.CompletedTask;
        } finally {
            opened?.Destroy();
        }
    });

    // Windows' own messages, as every top-level window gets them.
    [Fact]
    public Task WindowsAskingToEndTheSessionWritesItAndKeepsEveryWindowOpen() => WithSession(async (session, window) => {
        window.Page.Editor.WriteText("before shutdown");
        window.FindReplace.ShowFind();
        window.FindReplace.Dialog!.Hide();
        window.AskToSaveWindow = _ => throw new InvalidOperationException("Windows ending the session asks nothing.");
        string KeptText() => File.ReadAllText(Path.Combine(BackupsFolder, ReadSession().Windows[0].Tabs[0].Backup!));

        NativeMethods.SendMessage(window.NativeHandle, QueryEndSession, 0, 0)
            .Should().Be(1, "the session may end");

        KeptText().Should().Be("before shutdown");
        window.IsBeingDeleted.Should().BeFalse();
        window.IsShown.Should().BeTrue();

        // Another program refused: the app goes on as it was, and so do the backups. A wxWidgets window
        // takes WM_ENDSESSION with wParam 0 for nothing more than that.
        NativeMethods.SendMessage(window.NativeHandle, EndSession, 0, 0);

        session.IsExiting.Should().BeFalse();
        var timer = (ManualDelayTimer)session.Timer;
        timer.IsRunning.Should().BeTrue();
        window.Page.Editor.WriteText(", and after");
        await session.BackUpAsync();
        KeptText().Should().Be("before shutdown, and after");

        // Asked again later, it writes again.
        window.Page.Editor.WriteText(" it");
        NativeMethods.SendMessage(window.NativeHandle, QueryEndSession, 0, 0).Should().Be(1);
        KeptText().Should().Be("before shutdown, and after it");
        NativeMethods.SendMessage(window.NativeHandle, EndSession, 0, 0);
    });

    // Not through WM_ENDSESSION, whose handling ends the process.
    [Fact]
    public Task WindowsEndingTheSessionWritesWhatWasTypedSinceItAsked() => WithSession(async (session, window) => {
        var ended = 0;
        session.SessionEnded += (_, _) => ended++;
        window.Page.Editor.WriteText("one");
        NativeMethods.SendMessage(window.NativeHandle, QueryEndSession, 0, 0);
        NativeMethods.SendMessage(window.NativeHandle, EndSession, 0, 0);
        window.Page.Editor.WriteText(" two");

        session.EndSession();
        session.EndSession();

        ended.Should().Be(1);
        session.IsExiting.Should().BeTrue();
        ((ManualDelayTimer)session.Timer).IsRunning.Should().BeFalse();
        var tab = ReadSession().Windows[0].Tabs[0];
        File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("one two");
        await Task.CompletedTask;
    });

    // The next service of the run, and one with no window left, answers for its own windows alone.
    [Fact]
    public Task ADisposedSessionHearsNothingOfWindowsEndingIt() => Gui.Run(() => {
        var session = CreateSession();
        var window = CreateWindow();
        session.Attach(window);
        window.Page.Editor.WriteText("unsaved");
        session.Dispose();
        window.AskToSaveWindow = _ => SaveChangesAnswer.Cancel;
        EventHandler<SessionEndingEventArgs> refuse = (_, e) => {
            e.Handled.Should().BeFalse("the disposed session answers nothing");
            e.Handled = true;
        };
        Application.SessionEnding += refuse;
        try {
            NativeMethods.SendMessage(window.NativeHandle, QueryEndSession, 0, 0).Should().Be(1);
            NativeMethods.SendMessage(window.NativeHandle, EndSession, 0, 0);

            File.Exists(SessionFile).Should().BeFalse();
        } finally {
            Application.SessionEnding -= refuse;
            window.Destroy();
        }
    });

    [Fact]
    public Task AFailedBackupKeepsTheOneBefore() => WithSession(async (session, window) => {
        window.Page.Editor.WriteText("first");
        await session.BackUpAsync();
        var path = Path.Combine(BackupsFolder, ReadSession().Windows[0].Tabs[0].Backup!);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        window.Page.Editor.WriteText(" second");
        await session.BackUpAsync();

        File.ReadAllText(path).Should().Be("first", "the write failed, and the backup before is whole");
        Directory.EnumerateFiles(BackupsFolder, "*.tmp").Should().BeEmpty();
        sink.Events.Should().Contain(item => item.Level == LogEventLevel.Error && item.MessageTemplate.Text.StartsWith("Couldn't write", StringComparison.Ordinal));

        File.SetAttributes(path, FileAttributes.Normal);
        await session.BackUpAsync();
        File.ReadAllText(path).Should().Be("first second", "the next write tries again");
    });

    // One large tab mustn't keep the others from being backed up, now or later.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ATabThereIsTooLittleMemoryForKeepsItsBackupAndTheOthersGetTheirs(bool isAsItsTextIsTaken) =>
        WithSession(async (session, window) => {
            var timer = (ManualDelayTimer)session.Timer;
            var large = window.Page;
            large.Editor.WriteText("large");
            await session.BackUpAsync();
            var backup = Path.Combine(BackupsFolder, ReadSession().Windows[0].Tabs[0].Backup!);

            large.Editor.WriteText(" more");
            var small = window.Tabs.AddUntitled();
            small.Editor.WriteText("small");
            if (isAsItsTextIsTaken) {
                session.BeforeCapture = page => {
                    if (ReferenceEquals(page, large)) {
                        throw new OutOfMemoryException();
                    }
                };
            } else {
                session.BeforeWrite = path => {
                    if (path == backup) {
                        throw new OutOfMemoryException();
                    }
                };
            }

            timer.Fire().Should().BeTrue();
            timer.IsRunning.Should().BeTrue("the next backup comes all the same");
            await Gui.WaitUntil(() => session.BackupsWritten == 2);
            await session.BackUpAsync();

            var tabs = ReadSession().Windows[0].Tabs;
            tabs.Should().HaveCount(2);
            tabs[0].Backup.Should().Be(Path.GetFileName(backup));
            File.ReadAllText(backup).Should().Be("large", "the backup before stays");
            File.ReadAllText(Path.Combine(BackupsFolder, tabs[1].Backup!)).Should().Be("small");
            sink.Events.Should().Contain(item => item.Level == LogEventLevel.Error && item.Exception is OutOfMemoryException);

            (session.BeforeCapture, session.BeforeWrite) = (null, null);
            timer.Fire().Should().BeTrue();
            await Gui.WaitUntil(() => session.BackupsWritten == 3);
            File.ReadAllText(backup).Should().Be("large more", "it's tried again");
        });

    /// <summary>What a run whose last write failed left on disk (<see cref="WithAFailedWrite"/>).</summary>
    /// <param name="Tab">The tab as the session file has it.</param>
    /// <param name="Files">The test's files as the first run left them, by their paths.</param>
    private sealed record Left(TabState Tab, Dictionary<string, byte[]> Files);

    private Dictionary<string, byte[]> ReadFiles() =>
        Directory.EnumerateFiles(Path.Combine(folder, "files")).ToDictionary(path => path, File.ReadAllBytes);

    /// <summary>
    /// A run in which base.txt gets "old " typed before its text and is backed up, then <paramref name="what"/> happens to
    /// it, then "new " is typed and the backup after that fails as <paramref name="failure"/> says; the app then ends as if
    /// it was killed.
    /// </summary>
    private async Task<Left> WithAFailedWrite(string what, string failure) {
        var path = WriteFile("base.txt", "base \u00E9\n");
        await WithSession(async (session, window) => {
            await window.OpenAsync(path);
            window.Documents.Ask = static _ => true;
            window.Page.Editor.WriteText("old ");
            await session.BackUpAsync();
            ReadSession().Windows[0].Tabs[0].Backup.Should().NotBeNull();

            var documents = window.Documents;
            documents.ChooseEncoding = static (_, _, _) => new EncodingChoice("Western", 1252, false);
            switch (what) {
                case "saved":
                    window.Page.Editor.WriteText("saved ");
                    (await documents.SaveAsync(window.Page)).Should().BeTrue();
                    break;
                case "loaded again":
                    File.WriteAllText(path, "theirs\n");
                    (await documents.ReloadAsync(window.Page)).Should().BeTrue();
                    break;
                case "saved elsewhere":
                    window.Page.Editor.WriteText("saved ");
                    documents.ChooseSavePath = (_, _) => Path.Combine(folder, "files", "other.txt");
                    (await documents.SaveAsAsync(window.Page)).Should().BeTrue();
                    break;
                case "saved with an encoding":
                    (await documents.SaveWithEncodingAsync(window.Page)).Should().BeTrue();
                    break;
                case "reopened with an encoding":
                    (await documents.ReopenWithEncodingAsync(window.Page)).Should().BeTrue();
                    window.Page.Text.Should().Be("base \u00C3\u00A9\n");
                    break;
                case "renamed":
                    var renamed = Path.Combine(folder, "files", "renamed.txt");
                    File.Move(path, renamed);
                    documents.FollowRename(window.Page.Document.Workspace!, path, renamed);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(what), what, null);
            }

            window.Page.Editor.WriteText("new ");
            window.Page.Document.IsModified.Should().BeTrue();
            switch (failure) {
                case "its text isn't taken":
                    session.BeforeCapture = static _ => throw new OutOfMemoryException();
                    break;
                case "its edit isn't found":
                    window.Page.BeforeReadingWhole = static () => throw new OutOfMemoryException();
                    window.Page.Undo().Should().BeTrue();
                    window.Page.IsBehind.Should().BeTrue();
                    window.Page.Editor.IsModified = true;
                    break;
                case "its backup isn't written":
                    session.BeforeWrite = static written => {
                        if (written.EndsWith(SessionService.BackupExtension, StringComparison.Ordinal)) {
                            throw new IOException();
                        }
                    };
                    break;
                case "the session isn't written":
                    session.BeforeWrite = written => {
                        if (written == SessionFile) {
                            throw new IOException();
                        }
                    };
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(failure), failure, null);
            }

            await session.BackUpAsync();
            // Nothing is written as the window goes.
            session.Dispose();
        });

        var tab = ReadSession().Windows.Should().ContainSingle().Subject.Tabs.Should().ContainSingle().Subject;
        return new Left(tab, ReadFiles());
    }

    /// <summary>
    /// The next start: the older text is back, unsaved, in UTF-8, in the file <paramref name="name"/>, and a file changed
    /// since that text was made was asked about, when <paramref name="isAsked"/>; no file is written.
    /// </summary>
    private async Task OlderTextComesBack(Left left, string name, bool isAsked) {
        List<string> asked = [];
        await WithStarted(new CapturingAnnouncer(), async (_, window, state) => {
            window.Documents.Ask = question => {
                asked.Add(question.Text);
                return false;
            };
            await window.RestoreAsync(state);

            var page = window.Tabs.Pages.Should().ContainSingle().Subject;
            page.DocumentName.Should().Be(name);
            page.Text.Should().Be("old base \u00E9\n");
            page.Document.IsModified.Should().BeTrue();
            page.Document.Format.Should().Be(new TextFileFormat(CodePage.Utf8, false, LineEnding.Lf));
            if (isAsked) {
                asked.Should().Equal($"{name} changed on disk. Reload it and lose your changes?");
            } else {
                asked.Should().BeEmpty();
            }
        });
        ReadFiles().Should().BeEquivalentTo(left.Files);
    }

    // The older text with what the document knows of its file now would be saved over a newer file without a question.
    [Theory]
    [InlineData("saved", "its text isn't taken", "base.txt", true)]
    [InlineData("saved", "its edit isn't found", "base.txt", true)]
    [InlineData("saved", "its backup isn't written", "base.txt", true)]
    [InlineData("loaded again", "its text isn't taken", "base.txt", true)]
    [InlineData("loaded again", "its backup isn't written", "base.txt", true)]
    [InlineData("saved elsewhere", "its text isn't taken", "other.txt", true)]
    [InlineData("saved elsewhere", "its backup isn't written", "other.txt", true)]
    [InlineData("saved with an encoding", "its text isn't taken", "base.txt", true)]
    [InlineData("saved with an encoding", "its backup isn't written", "base.txt", true)]
    // The file holds what it did: only the encoding must be the older text's.
    [InlineData("reopened with an encoding", "its text isn't taken", "base.txt", false)]
    [InlineData("reopened with an encoding", "its backup isn't written", "base.txt", false)]
    // The same file under another name.
    [InlineData("renamed", "its text isn't taken", "renamed.txt", false)]
    [InlineData("renamed", "its backup isn't written", "renamed.txt", false)]
    public async Task AFailedBackupKeepsTheOneBeforeWithTheFileItWasMadeAgainst(string what, string failure, string name, bool isAsked) {
        var left = await WithAFailedWrite(what, failure);

        left.Tab.Path.Should().Be(Path.Combine(folder, "files", name));
        File.ReadAllText(Path.Combine(BackupsFolder, left.Tab.Backup!)).Should().Be("old base \u00E9\n");
        left.Tab.DiskContent.Should().Be(ContentFingerprint.Of("base \u00E9\n"u8));
        await OlderTextComesBack(left, name, isAsked);
    }

    // As when the app is killed after the backups are written and before the session file is, which names the older backup
    // still: were the new text written over that one, a text saved elsewhere since would come back as base.txt's.
    [Theory]
    [InlineData("saved", true)]
    [InlineData("loaded again", true)]
    [InlineData("saved elsewhere", false)]
    [InlineData("saved with an encoding", true)]
    [InlineData("reopened with an encoding", false)]
    public async Task ABackupWrittenWithoutItsSessionFileLeavesTheOneBeforeWhole(string what, bool isAsked) {
        var left = await WithAFailedWrite(what, "the session isn't written");

        left.Tab.Path.Should().Be(Path.Combine(folder, "files", "base.txt"));
        BackupFiles().Should().HaveCount(2, "the new text is beside the one before");
        await OlderTextComesBack(left, "base.txt", isAsked);
    }

    [Fact]
    public Task ABackupAfterASaveIsKeptWithTheFileSavedAndTheOneBeforeGoes() => WithSession(async (session, window) => {
        var path = WriteFile("base.txt", "base\n");
        await window.OpenAsync(path);
        var page = window.Page;
        page.Editor.WriteText("old ");
        await session.BackUpAsync();
        var before = ReadSession().Windows[0].Tabs[0].Backup;
        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        page.Editor.WriteText("new ");
        session.BeforeCapture = static _ => throw new OutOfMemoryException();

        session.WriteNow().Should().BeFalse("the window must ask on exiting");
        ReadSession().Windows[0].Tabs[0].Backup.Should().Be(before);

        session.BeforeCapture = null;
        session.WriteNow().Should().BeTrue();
        var tab = ReadSession().Windows[0].Tabs[0];
        tab.DiskContent.Should().Be(ContentFingerprint.Of("old base\n"u8)).And.Be(page.Document.DiskContent);
        File.ReadAllText(Path.Combine(BackupsFolder, tab.Backup!)).Should().Be("old new base\n");
        BackupFiles().Should().Equal(tab.Backup);
    });

    // The new backup is on disk, but no session file names it: a later one must, or delete it.
    [Fact]
    public Task ABackupNoSessionFileCameToNameIsDeletedOnceItIsNoLongerNeeded() => WithSession(async (session, window) => {
        await window.OpenAsync(WriteFile("base.txt", "base\n"));
        var page = window.Page;
        page.Editor.WriteText("old ");
        session.BeforeWrite = written => {
            if (written == SessionFile) {
                throw new IOException();
            }
        };
        await session.BackUpAsync();
        BackupFiles().Should().ContainSingle();

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        session.BeforeWrite = null;
        await session.BackUpAsync();

        ReadSession().Windows[0].Tabs[0].Backup.Should().BeNull();
        BackupFiles().Should().BeEmpty();
    });

    // Named with no backup, it's read from its file, rather than from a backup that was never there.
    [Fact]
    public Task ATabWhoseFirstBackupFailsIsNamedWithNone() => WithSession(async (session, window) => {
        await window.OpenAsync(WriteFile("base.txt", "base\n"));
        window.Page.Editor.WriteText("new ");
        session.BeforeCapture = static _ => throw new OutOfMemoryException();

        session.WriteNow().Should().BeFalse();

        ReadSession().Windows[0].Tabs.Should().ContainSingle().Which.Backup.Should().BeNull();
        BackupFiles().Should().BeEmpty();
    });

    [Fact]
    public Task TheTimerGoesOnWhateverABackupFailsWith() => WithSession((session, window) => {
        var timer = (ManualDelayTimer)session.Timer;
        window.Page.Editor.WriteText("typed");
        session.BeforeCapture = _ => throw new InvalidOperationException();

        FluentActions.Invoking(timer.Fire).Should().Throw<InvalidOperationException>();

        timer.IsRunning.Should().BeTrue();
        return Task.CompletedTask;
    });

    // Its text is nowhere but in the tab, so the window asks; what Windows ends can't, but the other tabs are kept.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ExitingWithTooLittleMemoryForATabAsksAndKeepsTheOthers(bool isAsItsTextIsTaken) => Gui.Run(async () => {
        var session = CreateSession();
        var window = CreateWindow();
        try {
            session.Attach(window);
            var large = window.Page;
            large.Editor.WriteText("large");
            window.Tabs.AddUntitled().Editor.WriteText("small");
            if (isAsItsTextIsTaken) {
                session.BeforeCapture = page => {
                    if (ReferenceEquals(page, large)) {
                        throw new OutOfMemoryException();
                    }
                };
            } else {
                var isFirst = true;
                session.BeforeWrite = path => {
                    if (isFirst && path.EndsWith(SessionService.BackupExtension, StringComparison.Ordinal)) {
                        isFirst = false;
                        throw new OutOfMemoryException();
                    }
                };
            }

            var asked = 0;
            window.AskToSaveWindow = _ => {
                asked++;
                return SaveChangesAnswer.Cancel;
            };
            window.Close();

            await Gui.WaitUntil(() => asked == 1);
            await FlushPosted();
            window.IsDisposed.Should().BeFalse("Cancel keeps it open");
            session.IsExiting.Should().BeFalse();
            large.Text.Should().Be("large");
            File.ReadAllText(Path.Combine(BackupsFolder, ReadSession().Windows[0].Tabs[1].Backup!)).Should().Be("small");

            window.Tabs.AddUntitled().Editor.WriteText("typed since");
            session.EndSession();
            session.IsExiting.Should().BeTrue();
            File.ReadAllText(Path.Combine(BackupsFolder, ReadSession().Windows[0].Tabs[2].Backup!)).Should().Be("typed since");
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    // Its backup is of the text before the undo, and so is the page's own copy.
    [Fact]
    public Task AnUndoThereIsTooLittleMemoryToFindIsNeverTakenForBackedUp() => WithSession(async (session, window) => {
        var page = window.Page;
        page.Editor.WriteText("kept");
        page.Editor.WriteText(" undone");
        await session.BackUpAsync();
        var backup = Path.Combine(BackupsFolder, ReadSession().Windows[0].Tabs[0].Backup!);
        var before = page.Editor.Value;
        File.ReadAllText(backup).Should().Be(before);

        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();
        page.Undo().Should().BeTrue();
        page.Editor.IsModified = true;
        var after = page.Editor.Value;
        after.Should().NotBe(before);

        session.Exit().Should().BeFalse("the windows must ask");
        session.IsExiting.Should().BeFalse();
        File.ReadAllText(backup).Should().Be(before, "the backup before stays");

        page.BeforeReadingWhole = null;
        ((ManualDelayTimer)session.Timer).Fire().Should().BeTrue();
        await Gui.WaitUntil(() => session.BackupsWritten == 2);
        File.ReadAllText(backup).Should().Be(after);
        session.Exit().Should().BeTrue();
    });

    // The last window closes though its session couldn't all be written, and what is written after has no window left: the
    // tab whose unsaved text didn't come back must be there still, since the user was told that it's tried again.
    [Theory]
    [InlineData("a tab changed", true)]
    [InlineData("nothing changed", true)]
    [InlineData("nothing changed", false)]
    public async Task ATabKeptForLaterOutlivesTheLastWindowWhenExitingFails(string what, bool isRestored) {
        var path = WriteFile("dump.sql", "on disk\n");
        WriteSession(
            OneWindow(new TabState { Path = path, Backup = "w-1.txt", DiskContent = ContentFingerprint.Of(File.ReadAllBytes(path)) }),
            ("w-1.txt", "unsaved text")
        );
        var backup = Path.Combine(BackupsFolder, "w-1.txt");

        await WithStarted(new CapturingAnnouncer(), async (session, window, state) => {
            // Otherwise closed before its tabs came back.
            if (isRestored) {
                using (new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.None)) {
                    await window.RestoreAsync(state);
                }
            }

            session.IsRestoring = false;
            var asked = 0;
            if (what == "a tab changed") {
                window.Tabs.AddUntitled().Editor.WriteText("not kept");
                session.BeforeCapture = static _ => throw new OutOfMemoryException();
                window.AskToSaveWindow = _ => {
                    asked++;
                    return SaveChangesAnswer.DontSave;
                };
            } else {
                var isFirst = true;
                session.BeforeWrite = _ => {
                    if (isFirst) {
                        isFirst = false;
                        throw new IOException();
                    }
                };
            }

            window.Close();
            await Gui.WaitUntil(() => session.Windows.Count == 0);
            // Waits for what is written as the window goes.
            session.Dispose();

            asked.Should().Be(what == "a tab changed" ? 1 : 0);
            session.IsExiting.Should().BeFalse();
            var tab = ReadSession().Windows.Should().ContainSingle().Subject.Tabs.Should().ContainSingle().Subject;
            tab.Path.Should().Be(path);
            tab.Backup.Should().Be("w-1.txt");
            File.ReadAllText(backup).Should().Be("unsaved text");
        });

        await WithStarted(new CapturingAnnouncer(), async (_, window, state) => {
            await window.RestoreAsync(state);

            window.Page.Document.Path.Should().Be(path);
            window.Page.Text.Should().Be("unsaved text");
            window.Page.Document.IsModified.Should().BeTrue();
        });
    }

    [Fact]
    public Task WithNothingKeptForLaterTheLastWindowLeavesNoneBehind() => Gui.Run(async () => {
        var session = CreateSession();
        var window = CreateWindow();
        session.Attach(window);
        session.BeforeWrite = _ => {
            session.BeforeWrite = null;
            throw new IOException();
        };

        window.Close();
        await Gui.WaitUntil(() => session.Windows.Count == 0);
        session.Dispose();

        ReadSession().Windows.Should().BeEmpty();
    });

    [Fact]
    public Task ACorruptSessionIsSetAsideLoggedAndTheAppStartsEmpty() => Gui.Run(() => {
        Directory.CreateDirectory(BackupsFolder);
        File.WriteAllText(SessionFile, "{ \"windows\": [ broken");
        File.WriteAllText(Path.Combine(BackupsFolder, "w-t.txt"), "the user's text");

        using var session = CreateSession();
        var state = session.Load();

        state.Should().BeNull("the app starts with nothing to restore");
        File.Exists(SessionFile).Should().BeFalse();
        File.ReadAllText(SessionFile + SessionService.BrokenSuffix).Should().Be("{ \"windows\": [ broken");
        File.ReadAllText(Path.Combine(BackupsFolder + SessionService.BrokenSuffix, "w-t.txt"))
            .Should().Be("the user's text", "the text is kept for the user to find");
        sink.Events.Should().Contain(item => item.Level == LogEventLevel.Error && item.MessageTemplate.Text.Contains("doesn't parse", StringComparison.Ordinal));

        // The next write is a new session.
        session.WriteNow();
        File.Exists(SessionFile).Should().BeTrue();
    });

    // Another program has one of its backups at that moment: neither it nor those set aside before are lost.
    [Fact]
    public Task BackupsThatCantBeSetAsideStayAndSoDoTheOnesBefore() => Gui.Run(() => {
        var before = Directory.CreateDirectory(BackupsFolder + SessionService.BrokenSuffix).FullName;
        File.WriteAllText(Path.Combine(before, "w-0.txt"), "older text");
        Directory.CreateDirectory(BackupsFolder);
        File.WriteAllText(SessionFile, "{ broken");
        var backup = Path.Combine(BackupsFolder, "w-t.txt");
        File.WriteAllText(backup, "the user's text");

        using (new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.None)) {
            using var session = CreateSession();
            session.Load().Should().BeNull();
            session.WriteNow().Should().BeTrue();
        }

        File.ReadAllText(backup).Should().Be("the user's text");
        File.ReadAllText(Path.Combine(before, "w-0.txt")).Should().Be("older text");

        // The next one that can be set aside takes their place.
        File.WriteAllText(SessionFile, "{ broken");
        using var next = CreateSession();
        next.Load().Should().BeNull();

        Directory.Exists(BackupsFolder).Should().BeFalse();
        Directory.GetFiles(before).Should().Equal(Path.Combine(before, "w-t.txt"));
        Directory.GetDirectories(folders.Session).Should().Equal(before);
    });

    // Held by another program, or in a folder that denies access: nothing is written, and no backup is deleted.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASessionThatCantBeReadIsNeverOverwritten(bool isDenied) => Gui.Run(() => {
        WriteSession(OneWindow(new TabState { UntitledName = "Untitled 1", Backup = "w-1.txt" }), ("w-1.txt", "unsaved text"));
        var before = File.ReadAllBytes(SessionFile);

        using var session = CreateSession();
        using (IDisposable barred = isDenied
            ? new DeniedFolder(folders.Session)
            : new FileStream(SessionFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
            session.Load().Should().BeNull();
            session.WriteNow().Should().BeFalse();
        }

        // It can be read again, and still isn't this run's to write.
        session.WriteNow().Should().BeFalse();
        File.ReadAllBytes(SessionFile).Should().Equal(before);
        File.ReadAllText(Path.Combine(BackupsFolder, "w-1.txt")).Should().Be("unsaved text");
    });

    // Its unsaved tabs wouldn't come back: the last window asks, as a window with no session does.
    [Fact]
    public Task ClosingTheLastWindowAsksWhenItsSessionCantBeWritten() => Gui.Run(async () => {
        Directory.CreateDirectory(folders.Session);
        File.WriteAllText(SessionFile, "{}");
        // A file where the backups folder goes: no backup can be written.
        File.WriteAllText(BackupsFolder, "not a folder");
        var session = CreateSession();
        var window = CreateWindow();
        try {
            session.Attach(window);
            window.Page.Editor.WriteText("only here");
            List<IReadOnlyList<string>> asked = [];
            var answer = SaveChangesAnswer.Cancel;
            window.AskToSaveWindow = names => {
                asked.Add(names);
                return answer;
            };

            using (new FileStream(SessionFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
                window.Close();
                await Gui.WaitUntil(() => asked.Count == 1);
            }

            await FlushPosted();
            window.IsDisposed.Should().BeFalse("Cancel keeps it open");
            session.IsExiting.Should().BeFalse();
            window.Page.Editor.Value.Should().Be("only here");
            File.ReadAllText(SessionFile).Should().Be("{}", "the session file was held");

            answer = SaveChangesAnswer.DontSave;
            window.Close();
            await Gui.WaitUntil(() => window.IsDisposed);
            asked.Should().HaveCount(2, "the backup still couldn't be written");
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    [Fact]
    public Task ClosingTheLastWindowAsksWhenItsSessionCouldntBeRead() => Gui.Run(async () => {
        Directory.CreateDirectory(folders.Session);
        File.WriteAllText(SessionFile, "{}");
        var session = CreateSession();
        using (new FileStream(SessionFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
            session.Load().Should().BeNull();
        }

        var window = CreateWindow();
        try {
            session.Attach(window);
            window.Page.Editor.WriteText("unsaved");
            List<IReadOnlyList<string>> asked = [];
            window.AskToSaveWindow = names => {
                asked.Add(names);
                return SaveChangesAnswer.DontSave;
            };

            session.WriteNow().Should().BeFalse("a session that couldn't be read is never overwritten");
            window.Close();

            await Gui.WaitUntil(() => window.IsDisposed);
            asked.Should().ContainSingle();
            File.ReadAllText(SessionFile).Should().Be("{}");
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    // Each window asks in turn, as closing it alone does; Cancel keeps it, and those after it, open.
    [Fact]
    public Task FileExitAsksEachWindowWhenTheSessionCantBeWritten() => Gui.Run(async () => {
        Directory.CreateDirectory(folders.Session);
        File.WriteAllText(BackupsFolder, "not a folder");
        var session = CreateSession();
        var first = CreateWindow();
        var second = CreateWindow();
        try {
            session.Attach(first);
            session.Attach(second);
            first.Page.Editor.WriteText("one");
            second.Page.Editor.WriteText("two");
            List<string> asked = [];
            first.AskToSaveWindow = names => {
                asked.Add("first");
                return SaveChangesAnswer.DontSave;
            };
            second.AskToSaveWindow = names => {
                asked.Add("second");
                return SaveChangesAnswer.Cancel;
            };

            first.ProcessCommand((int)CommandId.Exit).Should().BeTrue();

            await Gui.WaitUntil(() => asked.Count == 2);
            await FlushPosted();
            asked.Should().Equal("first", "second");
            await Gui.WaitUntil(() => first.IsDisposed);
            second.IsDisposed.Should().BeFalse("Cancel keeps it open");
            second.Page.Editor.Value.Should().Be("two");
            session.IsExiting.Should().BeFalse();
        } finally {
            if (!first.IsDisposed) {
                first.Destroy();
            }

            if (!second.IsDisposed) {
                second.Destroy();
            }

            session.Dispose();
        }
    });

    [Fact]
    public Task NoSessionFileGivesNothingToRestore() => Gui.Run(() => {
        using var session = CreateSession();

        session.Load().Should().BeNull();
        sink.Events.Should().Contain(item => item.Level == LogEventLevel.Information);
    });

    [Fact]
    public Task ABackupNameOutsideTheBackupsFolderIsNeverRead() => Gui.Run(() => {
        File.WriteAllText(Path.Combine(folders.Session, "secret.txt"), "not a backup");
        using var session = CreateSession();

        session.ReadBackup(@"..\secret.txt").Should().BeNull();
        session.ReadBackup("missing.txt").Should().BeNull();
    });

    [Fact]
    public Task WindowsWithNoSessionAskBeforeTheyClose() => Gui.Run(async () => {
        var window = CreateWindow();
        try {
            window.Page.Editor.WriteText("unsaved");
            List<IReadOnlyList<string>> asked = [];
            window.AskToSaveWindow = names => {
                asked.Add(names);
                return SaveChangesAnswer.DontSave;
            };

            window.Close();

            await Gui.WaitUntil(() => window.IsDisposed);
            asked.Should().ContainSingle();
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }
        }
    });

    [Fact]
    public void TheWindowsQuestionNamesItsFiles() =>
        SaveChangesDialog.WindowQuestion(["a.txt", "Untitled 1"])
            .Should().Be("Save changes to a.txt, Untitled 1 before closing the window?");

    /// <summary>Lets every message posted before it run.</summary>
    private static async Task FlushPosted() {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(() => done.SetResult());
        await done.Task.WaitAsync(Gui.Timeout);
    }
}
