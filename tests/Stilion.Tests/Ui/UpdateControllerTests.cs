using AwesomeAssertions;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Updates as the user meets them: the background check's one notification and its actions, Help, Check for Updates
/// and its answers, and the way out, on which nothing is lost: the session is on the disk before the installer starts,
/// which doesn't start when it isn't, and every window closes only once it runs.
/// </summary>
public sealed class UpdateControllerTests: IDisposable {
    private const string Checking = "Checking for updates. Press Esc to cancel.";

    private readonly string root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", "controller-" + Guid.NewGuid().ToString("N"));
    private readonly AppFolders folders;
    private readonly SettingsService settings;
    private readonly FakeUpdateService updates = new();
    private readonly CapturingAnnouncer announcer = new();
    private readonly NotificationCenter notifications = new() { IsAppActive = static () => true };
    private readonly UpdateController controller;
    private readonly List<string> shown = [];

    public UpdateControllerTests() {
        folders = new AppFolders(Path.Combine(root, "Roaming"), Path.Combine(root, "Local"));
        settings = new SettingsService(folders);
        controller = new UpdateController(updates, settings, notifications) {
            ShowDialog = dialog => shown.Add(dialog.MessageText.Label),
            // The window last activated, or made: a test's window never has the foreground.
            IsInUse = window => notifications.IsAppActive() && ReferenceEquals(notifications.ActiveWindow, window),
        };
    }

    private string SessionFile => Path.Combine(folders.Session, SessionService.FileName);

    public void Dispose() => FolderDeleter.Delete(root);

    private MainWindow CreateWindow() {
        MainWindow window = new(folders, settings, _ => announcer, FakeAssociationRegistry.CreateService(), null, notifications, controller) {
            BringForward = static () => { },
            AskToSaveWindow = names => throw new InvalidOperationException($"Asked to save {String.Join(", ", names)}."),
        };
        MainWindowBuilder.ShowInBackground(window);
        return window;
    }

    /// <summary>Runs <paramref name="body"/> with <paramref name="count"/> windows, their session kept.</summary>
    private Task WithWindows(int count, Func<SessionService, List<MainWindow>, Task> body) => Gui.Run(async () => {
        SessionService session = new(folders) { Timer = new ManualDelayTimer() };
        var windows = Enumerable.Range(0, count).Select(_ => CreateWindow()).ToList();
        try {
            windows.ForEach(session.Attach);
            announcer.Clear();
            await body(session, windows);
        } finally {
            foreach (var window in windows.Where(window => !window.IsDisposed)) {
                window.Destroy();
            }

            session.Dispose();
        }
    });

    private Task WithWindow(Func<MainWindow, Task> body) => WithWindows(1, (_, windows) => body(windows[0]));

    /// <summary>Tells <paramref name="window"/> that the user went to it, as Windows does.</summary>
    private static void Activate(MainWindow window) =>
        InteropMethods.SendMessage(window.NativeHandle, Win32Messages.WmActivate, Win32Messages.Activated, 0);

    private void Find(string version = "1.0.0.250") =>
        updates.Result = UpdateCheckResult.Available(FakeUpdateService.UpdateTo(version));

    [Fact]
    public Task AVersionFoundInTheBackgroundIsToldOfOnceAndMovesNothing() => WithWindow(async window => {
        Find();

        (await controller.CheckInBackgroundAsync()).Should().BeTrue();
        await controller.CheckInBackgroundAsync();

        announcer.Messages.Should().Equal("Stilion 1.0.0.250 is available.");
        var notification = notifications.For(window).Should().ContainSingle().Subject;
        notification.Actions.Select(action => action.Label).Should().Equal("&Install", "S&kip This Version");
        shown.Should().BeEmpty();
        Window.FindFocus().Should().BeSameAs(window.Editor);
        window.PanelSplitter.IsPaneShown.Should().BeFalse();

        Find("1.0.0.300");
        await controller.CheckInBackgroundAsync();
        notifications.For(window).Should().ContainSingle().Which.Message.Should().Be("Stilion 1.0.0.300 is available.");
    });

    [Fact]
    public Task DismissedItIsToldOfAgainAnotherDay() => WithWindow(async window => {
        Find();
        await controller.CheckInBackgroundAsync();
        notifications.Dismiss(notifications.For(window)[0]);

        await controller.CheckInBackgroundAsync();

        announcer.Messages.Should().HaveCount(2);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ABackgroundCheckThatFindsNothingSaysNothing(bool works) => WithWindow(async window => {
        updates.Result = works ? UpdateCheckResult.UpToDate : UpdateCheckResult.Failed;

        (await controller.CheckInBackgroundAsync()).Should().Be(works);

        announcer.Messages.Should().BeEmpty();
        notifications.For(window).Should().BeEmpty();
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
    });

    [Fact]
    public Task TheNotificationsInstallShowsTheDialogAndLeavesItListed() => WithWindow(async window => {
        Find();
        await controller.CheckInBackgroundAsync();
        window.Commands.Run(CommandId.Notifications);

        window.NotificationsPane.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeTrue();

        shown.Should().Equal($"Stilion 1.0.0.250 is available. You have {AppVersion.Current}.");
        notifications.For(window).Should().ContainSingle("the user may put the dialog off");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASkippedVersionIsntToldOfAgainButTheNextOneIs(bool fromTheDialog) => WithWindow(async window => {
        Find();
        await controller.CheckInBackgroundAsync();
        if (fromTheDialog) {
            controller.ShowDialog = dialog => Dialogs.ButtonClicker.Click(dialog, dialog.SkipButton);
        }

        notifications.For(window)[0].Actions[fromTheDialog ? 0 : 1].Run();

        settings.Current.Updates.SkippedVersion.Should().Be("1.0.0.250");
        notifications.For(window).Should().BeEmpty();
        announcer.Clear();
        await controller.CheckInBackgroundAsync();
        announcer.Messages.Should().BeEmpty();

        Find("1.0.0.251");
        await controller.CheckInBackgroundAsync();
        announcer.Messages.Should().Equal("Stilion 1.0.0.251 is available.");
    });

    [Fact]
    public Task CheckForUpdatesShowsANewVersionAtOnceSkippedOrNot() => WithWindow(async window => {
        Find();
        settings.Update(settings.Current with { Updates = new() { SkippedVersion = "1.0.0.250" } });

        window.Commands.Run(CommandId.CheckForUpdates).Should().BeTrue();
        await Gui.WaitUntil(() => shown.Count == 1);

        announcer.Messages.Should().Equal(Checking);
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
        notifications.For(window).Should().BeEmpty();
    });

    [Theory]
    [InlineData(true, "Stilion is up to date.")]
    [InlineData(false, "Stilion couldn't check for updates. Try again later.")]
    public Task CheckForUpdatesSaysWhenThereIsNoneOrItFailed(bool works, string answer) => WithWindow(async window => {
        updates.Result = works ? UpdateCheckResult.UpToDate : UpdateCheckResult.Failed;

        await controller.CheckAsync(window);

        announcer.Messages.Should().Equal(Checking, answer);
        window.GetStatusText(StatusBarField.Message).Should().Be(answer);
        shown.Should().BeEmpty();
        Window.FindFocus().Should().BeSameAs(window.Editor);
    });

    [Fact]
    public Task AskedTwiceItChecksOnce() => WithWindow(async window => {
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var first = controller.CheckAsync(window);

        await controller.CheckAsync(window);
        answer.SetResult();
        await first;

        updates.Checks.Should().Be(1);
        announcer.Messages.Should().Equal(Checking, Checking, "Stilion is up to date.");
    });

    // The user went on with something else while the server took its time.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ANewVersionTakesNoFocusFromAnotherProgramOrADialog(bool isDialogOpen) => WithWindow(async window => {
        Find();
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(window);
        if (isDialogOpen) {
            window.IsEnabled = false;
        } else {
            notifications.IsAppActive = static () => false;
        }

        answer.SetResult();
        await checking;

        shown.Should().BeEmpty();
        notifications.For(window).Should().ContainSingle();
    });

    // The user asked in one window and went on in another while the server took its time.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ANewVersionTakesNoFocusFromAnotherWindow(bool isBack) => WithWindows(2, async (_, windows) => {
        Find();
        Window? parent = null;
        controller.ShowDialog = dialog => {
            shown.Add(dialog.MessageText.Label);
            parent = dialog.Parent;
        };
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        Activate(windows[0]);
        var checking = controller.CheckAsync(windows[0]);
        Activate(windows[1]);
        if (isBack) {
            Activate(windows[0]);
        }

        answer.SetResult();
        await checking;

        parent.Should().BeSameAs(isBack ? windows[0] : null);
        shown.Should().HaveCount(isBack ? 1 : 0);
        string[] told = isBack ? [Checking] : [Checking, "Stilion 1.0.0.250 is available."];
        announcer.Messages.Should().Equal(told);
        notifications.For(windows[1]).Should().HaveCount(isBack ? 0 : 1);
        windows[0].GetStatusText(StatusBarField.Message).Should().BeEmpty();
    });

    // The user went on typing until the server's answer came: they haven't left the document for the dialog.
    [Fact]
    public Task TheDialogDoesntSaveTheDocumentTheFocusLeavesForIt() => WithWindow(async window => {
        Find();
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "mine.txt");
        await File.WriteAllTextAsync(path, "on disk\n");
        await window.OpenAsync(path);
        var page = window.Page;
        Task<bool>? closing = null;
        controller.ShowDialog = _ => {
            // A real one, which runs what was posted while it's open.
            closing = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5));
            MessageBox.Show("An update", App.Name, MessageDialogStyle.Ok, window);
        };
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(window);
        page.Editor.WriteText("changed ");
        var losses = 0;
        page.Editor.LostFocus += (_, e) => {
            e.Skip();
            losses++;
        };

        answer.SetResult();
        await checking;

        (await closing!).Should().BeTrue();
        losses.Should().BePositive("or this test shows nothing");
        page.Editor.HasFocus.Should().BeTrue();
        window.AutoSaver.SavesTried.Should().Be(0);

        // Leaving it does.
        window.Splitter.ShowPane();
        window.Explorer.Tree.SetFocus();
        await Gui.WaitUntil(() => window.AutoSaver.SavesTried == 1);
        await window.AutoSaver.Saving;
        (await File.ReadAllTextAsync(path)).Should().Be("changed on disk\n");
    });

    [Fact]
    public Task AWindowInTheBackgroundIsntInUse() => WithWindow(window => {
        new UpdateController(updates, settings, notifications).IsInUse(window).Should().BeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public Task EscapeCancelsTheCheckWhichThenSaysNothingMore() => WithWindow(async window => {
        Find();
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(window);

        window.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeTrue();
        await checking;
        answer.SetResult();

        announcer.Messages.Should().Equal(Checking, "The check for updates was canceled.");
        window.GetStatusText(StatusBarField.Message).Should().Be("The check for updates was canceled.");
        notifications.For(window).Should().BeEmpty();
        shown.Should().BeEmpty();
        window.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeFalse("there is nothing left to cancel");
    });

    // The answer of the canceled one must not be taken for the new one's, nor end its wait.
    [Fact]
    public Task CanceledItCanBeRunAgainAtOnce() => WithWindow(async window => {
        updates.CheckBlocker = new TaskCompletionSource().Task;
        var canceled = controller.CheckAsync(window);
        controller.CancelCheck(window).Should().BeTrue();
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(window);

        await canceled;
        checking.IsCompleted.Should().BeFalse();
        answer.SetResult();
        await checking;

        updates.Checks.Should().Be(2);
        announcer.Messages.Should().Equal(
            Checking,
            "The check for updates was canceled.",
            Checking,
            "Stilion is up to date."
        );
    });

    [Fact]
    public Task OnlyTheWindowThatAskedLastCancels() => WithWindows(2, async (_, windows) => {
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(windows[0]);
        await controller.CheckAsync(windows[1]);

        controller.CancelCheck(windows[0]).Should().BeFalse();
        answer.SetResult();
        await checking;

        announcer.Messages.Should().Equal(Checking, Checking, "Stilion is up to date.");
    });

    // Escape there cancels the name, and nothing else.
    [Fact]
    public Task EscapeInATreesRenameFieldLeavesTheCheckAlone() => WithWindow(async window => {
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        TreeCtrl tree = new(window, style: TreeCtrlStyle.EditLabels);
        tree.SetFocus();
        tree.EditLabel(tree.AddRoot("a.txt"));
        Window.FindFocus().Should().BeOfType<TextCtrl>();
        var checking = controller.CheckAsync(window);

        window.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeFalse();
        answer.SetResult();
        await checking;

        announcer.Messages.Should().Equal(Checking, "Stilion is up to date.");
    });

    // The background check told of it already, and its notification waits still.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task CheckForUpdatesTellsOfAVersionAlreadyListedToo(bool isDialogOpen) => WithWindow(async window => {
        Find();
        await controller.CheckInBackgroundAsync();
        announcer.Clear();
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(window);
        if (isDialogOpen) {
            window.IsEnabled = false;
        } else {
            notifications.IsAppActive = static () => false;
        }

        answer.SetResult();
        await checking;

        announcer.Messages.Should().Equal(Checking, "Stilion 1.0.0.250 is available.");
        notifications.For(window).Should().ContainSingle();
        shown.Should().BeEmpty();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheWindowThatAskedLastGetsTheAnswer(bool isThereOne) => WithWindows(2, async (_, windows) => {
        if (isThereOne) {
            Find();
        }

        Window? parent = null;
        controller.ShowDialog = dialog => parent = dialog.Parent;
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var first = controller.CheckAsync(windows[0]);
        await controller.CheckAsync(windows[1]);
        windows[0].GetStatusText(StatusBarField.Message).Should().BeEmpty("its answer goes to the other");
        windows[1].GetStatusText(StatusBarField.Message).Should().Be(Checking);

        answer.SetResult();
        await first;

        updates.Checks.Should().Be(1);
        parent.Should().BeSameAs(isThereOne ? windows[1] : null);
        windows[0].GetStatusText(StatusBarField.Message).Should().BeEmpty();
        windows[1].GetStatusText(StatusBarField.Message).Should().Be(isThereOne ? "" : "Stilion is up to date.");
    });

    // Closed by the user, who goes on in another window.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public Task TheAnswerComesThoughAWindowThatAskedHasClosed(bool isThereOne, bool hasOtherAsked) => WithWindows(2, async (_, windows) => {
        if (isThereOne) {
            Find();
        }

        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(windows[0]);
        if (hasOtherAsked) {
            await controller.CheckAsync(windows[1]);
        }

        windows[0].Destroy();
        await Gui.WaitUntil(() => windows[0].IsDisposed);
        announcer.Clear();
        answer.SetResult();
        await checking;

        if (isThereOne && hasOtherAsked) {
            shown.Should().ContainSingle();
        } else {
            shown.Should().BeEmpty("a dialog would take the focus from a window that asked nothing");
            announcer.Messages.Should().Equal(isThereOne ? "Stilion 1.0.0.250 is available." : "Stilion is up to date.");
        }
    });

    [Fact]
    public Task AfterAnUpdateItSaysThatItsInstalled() => WithWindow(window => {
        updates.LastAttempt = new UpdateAttempt(new Version(1, 0, 0, 250), IsInstalled: true);

        controller.TellOfLastAttempt();
        controller.TellOfLastAttempt();

        announcer.Messages.Should().Equal("Stilion was updated to 1.0.0.250.");
        notifications.For(window).Should().ContainSingle().Which.Actions.Should().BeEmpty();
        return Task.CompletedTask;
    });

    // Its installer couldn't: only this says so, and Install looks for the version again.
    [Fact]
    public Task AnUpdateThatWasntInstalledIsToldOfAndCanBeTriedAgain() => WithWindow(async window => {
        Find();
        updates.LastAttempt = new UpdateAttempt(new Version(1, 0, 0, 250), IsInstalled: false);

        controller.TellOfLastAttempt();
        await controller.CheckInBackgroundAsync();

        announcer.Messages.Should().Equal("The update to Stilion 1.0.0.250 wasn't installed.");
        var notification = notifications.For(window).Should().ContainSingle("the background check adds nothing").Subject;
        notification.Severity.Should().Be(NotificationSeverity.Error);
        notification.Actions.Select(action => action.Label).Should().Equal("&Install", "S&kip This Version");

        notification.Actions[0].Run();
        await Gui.WaitUntil(() => shown.Count == 1);
        shown.Should().Equal($"Stilion 1.0.0.250 is available. You have {AppVersion.Current}.");

        notification.Actions[1].Run();
        settings.Current.Updates.SkippedVersion.Should().Be("1.0.0.250");
        notifications.For(window).Should().BeEmpty();
    });

    [Fact]
    public Task WithNoUpdateBeforeItNothingIsTold() => WithWindow(window => {
        controller.TellOfLastAttempt();

        announcer.Messages.Should().BeEmpty();
        notifications.For(window).Should().BeEmpty();
        return Task.CompletedTask;
    });

    // Windows activated the first one last, though the second opened after it.
    [Fact]
    public Task TheNotificationsInstallShowsTheDialogOverTheWindowActiveLast() => WithWindows(2, async (_, windows) => {
        Find();
        await controller.CheckInBackgroundAsync();
        Window? parent = null;
        controller.ShowDialog = dialog => parent = dialog.Parent;

        Activate(windows[0]);
        notifications.For(windows[0])[0].Actions[0].Run();
        parent.Should().BeSameAs(windows[0]);

        Activate(windows[1]);
        notifications.For(windows[0])[0].Actions[0].Run();
        parent.Should().BeSameAs(windows[1]);
    });

    [Fact]
    public Task AWindowClosedMeanwhileIsToldNothing() => WithWindow(async window => {
        Find();
        TaskCompletionSource answer = new();
        updates.CheckBlocker = answer.Task;
        var checking = controller.CheckAsync(window);
        window.Destroy();
        await Gui.WaitUntil(() => window.IsDisposed);

        answer.SetResult();
        await checking;

        shown.Should().BeEmpty();
    });

    /// <summary>Has the dialog install as the user does, and gives what it said when it couldn't.</summary>
    private async Task<IReadOnlyList<string>> InstallFrom(MainWindow window) {
        List<string> errors = [];
        updates.Download = static (_, _) =>
            Task.FromResult<DownloadedUpdate?>(FakeUpdateService.MakeDownloaded(FakeUpdateService.UpdateTo()));
        controller.ShowDialog = dialog => {
            dialog.ShowError = message => {
                errors.Add(message);
                dialog.EndModal(dialog.LaterButton.Id);
            };
            Application.Post(async () => await dialog.InstallAsync());
            dialog.ShowModal();
        };

        controller.Show(window, FakeUpdateService.UpdateTo());
        await Task.Delay(100);
        return errors;
    }

    [Fact]
    public Task EveryWindowsSessionIsOnTheDiskBeforeTheInstallerStartsAndNothingAsks() => WithWindows(2, async (session, windows) => {
        windows[0].Page.Editor.WriteText("only here");
        windows[1].Page.Editor.WriteText("and there");
        List<string> backups = [];
        var openWindows = 0;
        updates.Install = _ => {
            File.ReadAllText(SessionFile).Should().Contain(".txt");
            backups.AddRange(Directory.GetFiles(session.BackupsFolder).Select(File.ReadAllText));
            openWindows = windows.Count(window => !window.IsDisposed && !window.IsBeingDeleted);
            return true;
        };

        (await InstallFrom(windows[1])).Should().BeEmpty();

        await Gui.WaitUntil(() => windows.TrueForAll(window => window.IsDisposed));
        backups.Should().BeEquivalentTo("only here", "and there");
        openWindows.Should().Be(2, "they close once the installer runs");
        session.IsExiting.Should().BeTrue();
        Directory.GetFiles(session.BackupsFolder).Should().HaveCount(2, "the next start brings them back");
    });

    [Fact]
    public Task WhenTheSessionCantBeWrittenNothingStartsAndNothingCloses() => WithWindows(2, async (session, windows) => {
        windows[0].Page.Editor.WriteText("only here");
        Directory.CreateDirectory(folders.Session);
        // A file where the backups' folder goes: no backup can be written.
        File.WriteAllText(session.BackupsFolder, "not a folder");
        updates.Install = static _ => throw new InvalidOperationException("Nothing may start.");

        (await InstallFrom(windows[1])).Should().ContainSingle().Which.Should().Contain("couldn't keep your unsaved changes");

        windows.Should().OnlyContain(window => !window.IsDisposed && !window.IsBeingDeleted);
        session.IsExiting.Should().BeFalse();
        windows[0].Page.Editor.Value.Should().Be("only here");
    });

    [Fact]
    public Task WhenTheInstallerDoesntStartStilionStaysOpenAndGoesOnKeepingTheSession() => WithWindows(1, async (session, windows) => {
        windows[0].Page.Editor.WriteText("before");
        updates.Install = static _ => false;

        (await InstallFrom(windows[0])).Should().Equal("The installer didn't start, so Stilion stays open. Nothing was installed.");

        windows[0].IsDisposed.Should().BeFalse();
        session.IsExiting.Should().BeFalse();
        windows[0].Page.Editor.WriteText(" and after");
        session.WriteNow().Should().BeTrue();
        Directory.GetFiles(session.BackupsFolder).Select(File.ReadAllText).Should().Equal("before and after");
    });

    // A copy that couldn't claim the session, as while another one hangs.
    [Fact]
    public Task WithNoSessionToKeepNothingStarts() => Gui.Run(async () => {
        updates.Install = static _ => throw new InvalidOperationException("Nothing may start.");
        var downloaded = FakeUpdateService.MakeDownloaded(FakeUpdateService.UpdateTo());

        (await controller.InstallAsync(null, downloaded)).Should().Be(InstallOutcome.SessionNotKept);

        File.Exists(downloaded.FilePath).Should().BeFalse();
    });

    // Typed while Windows asked for permission, say: ExitAllAsync writes it all once more, or asks.
    [Fact]
    public Task WhenTheLastWriteFailsTheUserIsAskedAndCancelKeepsStilionOpen() => WithWindows(1, async (session, windows) => {
        var window = windows[0];
        window.Page.Editor.WriteText("only here");
        List<IReadOnlyList<string>> asked = [];
        window.AskToSaveWindow = names => {
            asked.Add(names);
            return SaveChangesAnswer.Cancel;
        };
        FileStream? held = null;
        updates.Install = _ => {
            held = new FileStream(SessionFile, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        };

        try {
            await InstallFrom(window);
            await Gui.WaitUntil(() => asked.Count == 1);
        } finally {
            held?.Dispose();
        }

        window.IsDisposed.Should().BeFalse();
        window.Page.Editor.Value.Should().Be("only here");
    });

    [Fact]
    public Task ACopyRunApartNeverLooksForUpdates() => Gui.Run(() => {
        var window = MainWindowBuilder.Build(announcer);
        try {
            var command = window.Commands.Find(CommandId.CheckForUpdates)!;
            command.Label.Should().Be("Check for &Updates");
            command.Menu.Should().Be(CommandMenu.Help);

            window.Commands.Run(CommandId.CheckForUpdates).Should().BeFalse();

            announcer.Messages.Should().Equal("This copy of Stilion doesn't look for updates.");
        } finally {
            window.Destroy();
        }
    });
}
