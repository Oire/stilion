using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;

namespace Oire.Stilion.Tests;

/// <summary>
/// Startup's windows: the session's windows restored one after the other, the session held from
/// backing up until every one is back, the command line routed only after, and the last window going
/// ending the router and the session. The windows are made and shown in the background.
/// </summary>
public sealed class WindowStarterTests: IDisposable {
    /// <summary>The size each window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>The test's own folder: its files, and under <c>Local</c> its session.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(WindowStarterTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly AppFolders folders;
    private readonly ILogger logger = CollectingSink.CreateLogger().Logger;

    /// <summary>How many times the starter's work at idle time ran.</summary>
    private int idleCount;

    public WindowStarterTests() {
        Directory.CreateDirectory(Files);
        // The search for .editorconfig files stops here.
        File.WriteAllText(Path.Combine(Files, ".editorconfig"), "root = true\n");
        folders = new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
    }

    private string Files => Path.Combine(folder, "files");

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> in the test's files folder; returns its path.</summary>
    private string WriteFile(string name, string text) {
        var path = Path.Combine(Files, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Writes a session of one window for each of <paramref name="paths"/>, each with that file's tab.</summary>
    private void WriteSession(params string[] paths) {
        SessionState state = new() {
            Windows = [.. paths.Select(path => new WindowState { Tabs = [new TabState { Path = path }], ActiveTab = 0 })],
        };
        File.WriteAllBytes(
            Path.Combine(folders.Session, SessionService.FileName),
            JsonSerializer.SerializeToUtf8Bytes(state, SessionJsonContext.Readable.SessionState)
        );
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a starter whose windows are made over the test's folders and
    /// shown in the background, its session on a timer the test fires, and what it made; destroys
    /// every window it made.
    /// </summary>
    private Task WithStarter(Func<WindowStarter, SessionService, List<MainWindow>, Func<int>, Task> body) => Gui.Run(async () => {
        SessionService session = new(folders, logger) { Timer = new ManualDelayTimer() };
        List<MainWindow> made = [];
        var closedCount = 0;
        WindowStarter starter = new(
            () => {
                var window = MainWindowBuilder.Build(folders: folders);
                window.Size = window.FromDip(WindowSize);
                window.ShowError = message => throw new InvalidOperationException($"Told: {message}");
                window.ShowNewWindow = MainWindowBuilder.ShowInBackground;
                window.WindowOpened += (_, another) => made.Add(another);
                made.Add(window);
                return window;
            },
            MainWindowBuilder.ShowInBackground,
            session,
            () => closedCount++,
            () => idleCount++,
            logger
        );
        try {
            await body(starter, session, made, () => closedCount);
        } finally {
            foreach (var window in made.Where(window => !window.IsDisposed)) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    [Fact]
    public Task RestoresEveryWindowHoldingTheBackupsUntilTheLastIsBackThenRoutesTheCommandLine() {
        var a = WriteFile("a.txt", "first\n");
        var b = WriteFile("b.txt", "second\n");
        var routed = WriteFile("routed.txt", "routed\n");
        WriteSession(a, b);

        return WithStarter(async (starter, session, made, _) => {
            starter.Start(CommandLineRouter.CreateMessage(Files, [routed]));

            made.Should().HaveCount(2, "a window for each the session kept");
            session.IsRestoring.Should().BeTrue("nothing is backed up until every window is back");
            starter.Restored.IsCompleted.Should().BeFalse();

            await starter.Restored.WaitAsync(Gui.Timeout);

            session.IsRestoring.Should().BeFalse();
            session.Windows.Should().Equal(made);
            made[0].Tabs.Find(WorkspaceKind.Local, a).Should().NotBeNull();
            made[1].Tabs.Find(WorkspaceKind.Local, b).Should().NotBeNull();
            made.Should().OnlyContain(window => window.IsShown);
            await Gui.WaitUntil(() => made.Any(window => window.Tabs.Find(WorkspaceKind.Local, routed) is not null));
            made.Should().HaveCount(2, "the command line opened in a window already there");
        });
    }

    // Such a file takes many seconds: the next window and the command line don't wait for it, but the backups do.
    [Fact]
    public Task NothingWaitsForALargeFileOfTheSession() {
        var large = WriteFile("large.sql", new string('x', 500));
        var b = WriteFile("b.txt", "second\n");
        WriteSession(large, b);

        return WithStarter(async (starter, session, made, _) => {
            starter.Start(null);
            foreach (var window in made) {
                window.Documents.UnaskedFileBytes = 100;
                window.Documents.PiecewiseLength = 100;
            }

            var isLargeBack = false;
            var isRestoring = false;
            var noted = starter.Restored.ContinueWith(
                _ => {
                    isLargeBack = made[0].Tabs.Find(WorkspaceKind.Local, large) is not null;
                    isRestoring = session.IsRestoring;
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.FromCurrentSynchronizationContext()
            );
            await noted.WaitAsync(Gui.Timeout);

            made.Should().OnlyContain(window => window.IsShown);
            made[1].Tabs.Find(WorkspaceKind.Local, b).Should().NotBeNull();
            isLargeBack.Should().BeFalse();
            isRestoring.Should().BeTrue("the large file's tab may have a backup");

            await Gui.WaitUntil(() => !session.IsRestoring);
            made[0].Page.Document.Path.Should().Be(large);
        });
    }

    // What went wrong is logged, and the window shows all the same: what is typed there is kept beside what the session had.
    [Fact]
    public Task AWindowWhoseRestoreFailsKeepsTheTabsThatDidntComeBack() {
        var a = WriteFile("a.txt", "first\n");
        var b = WriteFile("b.txt", "second\n");
        WriteSession(a, b);

        return WithStarter(async (starter, session, made, _) => {
            starter.Start(null);
            made[0].Tabs.BeforePiece = () => throw new InvalidOperationException("Fails in this test.");

            await starter.Restored.WaitAsync(Gui.Timeout);
            await Gui.WaitUntil(() => !session.IsRestoring);
            made[0].IsShown.Should().BeTrue();
            made[0].Tabs.AddUntitled().Editor.WriteText("mine");
            await session.BackUpAsync();

            var state = JsonSerializer.Deserialize(
                File.ReadAllBytes(session.FilePath),
                SessionJsonContext.Readable.SessionState
            )!;
            state.Windows[0].Tabs.Select(tab => tab.Path).Should().Equal(a, null);
            File.ReadAllText(Path.Combine(session.BackupsFolder, state.Windows[0].Tabs[1].Backup!)).Should().Be("mine");
            state.Windows[1].Tabs.Select(tab => tab.Path).Should().Equal(b);
        });
    }

    [Fact]
    public Task WithNoSessionOpensOneWindowAndIsRestoredAtOnce() => WithStarter((starter, session, made, _) => {
        starter.Start(null);

        made.Should().ContainSingle().Which.IsShown.Should().BeTrue();
        starter.Restored.IsCompletedSuccessfully.Should().BeTrue();
        session.IsRestoring.Should().BeFalse();
        return Task.CompletedTask;
    });

    // The app writes wxWidgets' errors to the log then, and the windows it started with may be closed by now.
    [Fact]
    public Task AWindowOpenedFromAnotherHasTheWorkAtIdleTimeTooAndOnce() => WithStarter(async (starter, _, made, _) => {
        starter.Start(null);
        made[0].Commands.Run(CommandId.NewWindow).Should().BeTrue();
        made.Should().HaveCount(2);
        made[0].Destroy();
        await Gui.WaitUntil(() => made[0].IsDisposed);

        var idleTimes = 0;
        idleCount = 0;
        made[1].Idle += (_, e) => {
            e.Skip();
            idleTimes++;
        };
        await Gui.WaitUntil(() => idleTimes >= 3);

        idleCount.Should().Be(idleTimes);
    });

    // The installer's last page with both boxes checked: the second copy hands over what the first didn't have, or the other way round.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LaunchingStilionAndChoosingItsFilesOpenOneWindow(bool isPageFirst) {
        WriteSession(WriteFile("a.txt", "first\n"));

        return WithStarter(async (starter, _, made, _) => {
            var page = CommandLineRouter.CreateMessage(Files, [], isForFileAssociations: true);
            var shownCount = 0;
            starter.Start(isPageFirst ? page : null);
            made[0].ShowSettingsDialog = _ => {
                shownCount++;
                return StandardId.Cancel;
            };
            shownCount.Should().Be(0, "the window isn't back yet");

            await starter.Router.RouteAsync(isPageFirst ? CommandLineRouter.CreateMessage(Files, []) : page);
            await Gui.WaitUntil(() => shownCount > 0);

            shownCount.Should().Be(1);
            made.Should().ContainSingle().Which.IsShown.Should().BeTrue();
        });
    }

    [Fact]
    public Task TheLastWindowGoingClosesTheRouterAndTheSession() {
        WriteSession(WriteFile("a.txt", "first\n"), WriteFile("b.txt", "second\n"));

        return WithStarter(async (starter, session, made, closedCount) => {
            starter.Start(null);
            await starter.Restored.WaitAsync(Gui.Timeout);

            made[0].Destroy();
            await Gui.WaitUntil(() => made[0].IsDisposed);
            closedCount().Should().Be(0, "a window is left");
            made[1].Destroy();

            await Gui.WaitUntil(() => closedCount() == 1);
            session.Windows.Should().BeEmpty();
            await starter.Router.RouteAsync(CommandLineRouter.CreateMessage(Files, [WriteFile("late.txt", "late\n")]));
            made.Should().HaveCount(2, "a command line taken after the last window went opens nothing");
        });
    }
}
