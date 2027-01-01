using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tests.Tools;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// A missing ripgrep as the user meets it: one notification whoever finds it out, the download its button starts, on
/// the status bar and stopped with Escape, and how that ended, said once.
/// </summary>
public sealed class RipgrepControllerTests: IDisposable {
    private const string Missing = "Search needs ripgrep, which wasn't found.";
    private const string Started = "Downloading ripgrep: 0%. Press Esc to cancel.";
    private const string Ready = "Ripgrep is ready. Search again.";

    private readonly ServedTool tool = new();
    private readonly SettingsService settings;
    private readonly CapturingAnnouncer announcer = new();
    private readonly NotificationCenter notifications = new() { IsAppActive = static () => true };

    public RipgrepControllerTests() => settings = new SettingsService(tool.Folders);

    public void Dispose() => tool.Dispose();

    /// <summary>A controller that finds only what <paramref name="downloader"/> downloads, never this computer's own.</summary>
    private RipgrepController Create(ToolDownloader downloader) => new(
        downloader,
        notifications,
        new RipgrepLocator(tool.Target, Path.GetPathRoot(tool.Target)!, static _ => null)
    );

    /// <summary>Runs <paramref name="body"/> with <paramref name="count"/> windows that share <paramref name="controller"/>.</summary>
    private Task WithWindows(int count, RipgrepController controller, Func<List<MainWindow>, Task> body) => Gui.Run(async () => {
        var windows = Enumerable.Range(0, count).Select(_ => {
            MainWindow window = new(
                tool.Folders,
                settings,
                _ => announcer,
                FakeAssociationRegistry.CreateService(),
                null,
                notifications,
                null,
                controller
            ) {
                BringForward = static () => { },
            };
            MainWindowBuilder.ShowInBackground(window);
            return window;
        }).ToList();
        try {
            announcer.Clear();
            await body(windows);
        } finally {
            foreach (var window in windows.Where(static window => !window.IsDisposed)) {
                window.Destroy();
            }
        }
    });

    private Task WithWindow(RipgrepController controller, Func<MainWindow, Task> body) =>
        WithWindows(1, controller, windows => body(windows[0]));

    private static string StatusOf(MainWindow window) => window.GetStatusText(StatusBarField.Message);

    private Notification Listed(MainWindow window) => notifications.For(window).Should().ContainSingle().Subject;

    /// <summary>A server that sends half of the archive, then nothing.</summary>
    private RipgrepController CreateStalling() {
        tool.Server.Stall("/tool.zip", 1000, new byte[550]);
        return Create(tool.CreateDownloader("/tool.zip", new string('0', 64), 1000));
    }

    [Fact]
    public Task TheNotificationsButtonDownloadsIt() {
        var controller = Create(tool.Serve(ServedTool.Zip()));
        return WithWindow(controller, async window => {
            controller.TellMissing(window);

            announcer.Messages.Should().Equal(Missing);
            Listed(window).Actions.Select(static action => action.Label).Should().Equal("Download &Ripgrep");
            Listed(window).Severity.Should().Be(NotificationSeverity.Warning);
            Window.FindFocus().Should().BeSameAs(window.Editor);
            tool.Server.Requests.Should().BeEmpty("only the user's press downloads anything");

            window.Commands.Run(CommandId.Notifications);
            announcer.Clear();
            window.NotificationsPane.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeTrue();
            await Gui.WaitUntil(() => announcer.Messages.Contains(Ready));

            announcer.Messages.Should().Equal(Started, Ready);
            StatusOf(window).Should().Be(Ready);
            notifications.For(window).Should().BeEmpty();
            window.RipgrepController.Locator.Locate().Path.Should().Be(tool.Executable, "the window's searches use it from now on");
        });
    }

    // The search pane and Quick Open both tell of it, and the user may search again without reading the list.
    [Fact]
    public Task WhileItsListedItsOnlySaidAgain() {
        var controller = Create(tool.Serve(ServedTool.Zip()));
        return WithWindows(2, controller, windows => {
            controller.TellMissing(windows[0]);
            var first = Listed(windows[0]);
            controller.TellMissing(windows[1]);

            announcer.Messages.Should().Equal(Missing, Missing);
            Listed(windows[1]).Should().BeSameAs(first);
            StatusOf(windows[1]).Should().Be(Missing);

            notifications.Dismiss(first);
            controller.TellMissing(windows[0]);
            Listed(windows[0]).Should().NotBeSameAs(first, "the user dismissed the first");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task OnceASearchFoundItTheNotificationGoes() {
        var controller = Create(tool.Serve(ServedTool.Zip()));
        return WithWindow(controller, window => {
            controller.NoteFound();
            controller.TellMissing(window);
            announcer.Clear();

            controller.NoteFound();

            notifications.For(window).Should().BeEmpty();
            announcer.Messages.Should().BeEmpty();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task AFailureTakesItsPlaceAndCanBeTriedAgain() {
        var archive = ServedTool.Zip();
        var controller = Create(tool.Serve(archive));
        // Another file of the same size first.
        tool.Server.Put("/tool.zip", new byte[archive.Length]);
        return WithWindow(controller, async window => {
            const string failure = "The file downloaded for ripgrep isn't the right one, so Stilion deleted it.";
            controller.TellMissing(window);
            announcer.Clear();

            await controller.DownloadAsync(window);

            announcer.Messages.Should().Equal(Started, failure);
            StatusOf(window).Should().BeEmpty();
            var notification = Listed(window);
            notification.Message.Should().Be(failure);
            notification.Severity.Should().Be(NotificationSeverity.Error);
            notification.Actions.Select(static action => action.Label).Should().Equal("&Try Again");
            tool.Left.Should().BeEmpty();

            tool.Server.Put("/tool.zip", archive);
            notification.Actions[0].Run();
            await Gui.WaitUntil(() => announcer.Messages.Contains(Ready));
            notifications.For(window).Should().BeEmpty();
        });
    }

    // The archive was the right one, but searches wouldn't find what was in it.
    [Fact]
    public Task ReadyIsSaidOnlyWhenItsReallyThere() {
        var controller = Create(tool.Serve(ServedTool.Zip(("ripgrep/bin/rg.exe", "elsewhere"))));
        return WithWindow(controller, async window => {
            await controller.DownloadAsync(window);

            announcer.Messages.Should().Equal(Started, "Stilion couldn't download ripgrep. The log has the details.");
        });
    }

    // From another copy of Stilion, or installed by the user.
    [Fact]
    public Task OneThatCameMeanwhileIsntDownloaded() {
        var controller = Create(tool.Serve(ServedTool.Zip()));
        return WithWindow(controller, async window => {
            controller.TellMissing(window);
            Directory.CreateDirectory(tool.Target);
            await File.WriteAllTextAsync(tool.Executable, "there", TestContext.Current.CancellationToken);

            await controller.DownloadAsync(window);

            announcer.Messages[^1].Should().Be(Ready);
            tool.Server.Requests.Should().BeEmpty();
            notifications.For(window).Should().BeEmpty();
        });
    }

    [Fact]
    public Task TheStatusBarShowsHowFarItIsAndEscapeStopsIt() {
        var controller = CreateStalling();
        return WithWindow(controller, async window => {
            const string halfway = "Downloading ripgrep: 50%. Press Esc to cancel.";
            controller.TellMissing(window);
            announcer.Clear();
            var downloading = controller.DownloadAsync(window);
            await Gui.WaitUntil(() => StatusOf(window) == halfway);
            announcer.Messages.Should().Equal([Started], "the rest is read on request");

            // A search meanwhile, and the button again.
            controller.TellMissing(window);
            await controller.DownloadAsync(window);
            announcer.Messages.Should().Equal(Started, halfway, halfway);

            window.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeTrue();
            await downloading;

            announcer.Messages[^1].Should().Be("The download was canceled.");
            StatusOf(window).Should().Be("The download was canceled.");
            Listed(window).Message.Should().Be(Missing, "the user may download it another time");
            tool.Left.Should().BeEmpty();
            tool.Server.Requests.Should().ContainSingle();
            window.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeFalse("there is nothing left to stop");
        });
    }

    // As the last window closes.
    [Fact]
    public Task DisposingItStopsTheDownload() {
        var controller = CreateStalling();
        return WithWindow(controller, async window => {
            var downloading = controller.DownloadAsync(window);
            await Gui.WaitUntil(() => tool.Left.Count > 0);

            controller.Dispose();
            await downloading.WaitAsync(Gui.Timeout);

            announcer.Messages.Should().Equal(Started);
            notifications.For(window).Should().BeEmpty();
            tool.Left.Should().BeEmpty();
        });
    }

    [Fact]
    public Task OnlyTheWindowThatAskedLastShowsItAndStopsIt() {
        var controller = CreateStalling();
        return WithWindows(2, controller, async windows => {
            var downloading = controller.DownloadAsync(windows[0]);
            await controller.DownloadAsync(windows[1]);

            StatusOf(windows[0]).Should().BeEmpty();
            controller.CancelDownload(windows[0]).Should().BeFalse();
            controller.CancelDownload(windows[1]).Should().BeTrue();
            await downloading;
        });
    }

    // Closed by the user, who goes on in another window.
    [Fact]
    public Task TheEndIsSaidThoughTheWindowThatAskedHasClosed() {
        var archive = ServedTool.Zip();
        var controller = Create(tool.Serve(archive));
        tool.Server.Trickle("/tool.zip", archive, 100, TimeSpan.FromMilliseconds(50));
        return WithWindows(2, controller, async windows => {
            InteropMethods.SendMessage(windows[1].NativeHandle, Win32Messages.WmActivate, Win32Messages.Activated, 0);
            var downloading = controller.DownloadAsync(windows[0]);
            windows[0].Destroy();
            await Gui.WaitUntil(() => windows[0].IsDisposed);

            await downloading;

            StatusOf(windows[1]).Should().Be(Ready);
        });
    }

    [Fact]
    public Task AWindowSearchesWithTheDownloadedCopyToo() => Gui.Run(() => {
        // With a controller of its own, as the app makes one.
        MainWindow window = new(tool.Folders, settings, _ => announcer, FakeAssociationRegistry.CreateService());
        try {
            var expected = Path.Combine(tool.Folders.GetToolFolder("ripgrep", ToolManifest.Embedded.GetTool("ripgrep").Version), "rg.exe");

            // Beside the program comes first: it's there only if a test put it there.
            window.RipgrepController.Locator.Locate().LookedAt.Should().Contain(expected);
        } finally {
            window.Destroy();
        }
    });
}
