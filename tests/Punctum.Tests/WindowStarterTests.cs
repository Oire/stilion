using System.Text.Json;
using AwesomeAssertions;
using Oire.Punctum.Engine.Workspaces;
using Oire.Punctum.Services;
using Oire.Punctum.Services.Session;
using Oire.Punctum.Tests.Documents;
using Oire.Punctum.Tests.Services;
using Oire.Punctum.Tests.Ui;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils;
using Serilog;
using WxKit;

namespace Oire.Punctum.Tests;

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
        "Punctum.Tests",
        nameof(WindowStarterTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly AppFolders folders;
    private readonly ILogger logger = CollectingSink.CreateLogger().Logger;

    public WindowStarterTests() {
        Directory.CreateDirectory(Files);
        // The search for .editorconfig files stops here.
        File.WriteAllText(Path.Combine(Files, ".editorconfig"), "root = true\n");
        folders = new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
    }

    private string Files => Path.Combine(folder, "files");

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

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
                made.Add(window);
                return window;
            },
            MainWindowBuilder.ShowInBackground,
            session,
            () => closedCount++,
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

    [Fact]
    public Task WithNoSessionOpensOneWindowAndIsRestoredAtOnce() => WithStarter((starter, session, made, _) => {
        starter.Start(null);

        made.Should().ContainSingle().Which.IsShown.Should().BeTrue();
        starter.Restored.IsCompletedSuccessfully.Should().BeTrue();
        session.IsRestoring.Should().BeFalse();
        return Task.CompletedTask;
    });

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
