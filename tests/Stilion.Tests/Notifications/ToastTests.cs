using AwesomeAssertions;
using Oire.Stilion.Notifications;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Notifications;

/// <summary>
/// Windows notifications, through a fake presenter: a toast in place of the announcement while another
/// application is in use, activating it, and the installer's shortcut, without which Windows is never asked.
/// </summary>
public sealed class ToastTests {
    private const string CommonPrograms = @"C:\ProgramData\Programs";
    private const string UserPrograms = @"C:\Users\someone\Programs";

    /// <summary>
    /// Shows a main window in the background, with another application in use, runs <paramref name="body"/> with
    /// its presenter, and destroys the window.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, FakeToastPresenter, CapturingAnnouncer, Task> body) => Gui.Run(async () => {
        FakeToastPresenter toasts = new();
        CapturingAnnouncer announcer = new();
        NotificationCenter center = new(toasts) { IsAppActive = static () => false };
        var window = MainWindowBuilder.Build(announcer, notifications: center);
        try {
            MainWindowBuilder.ShowInBackground(window);
            await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
            announcer.Clear();
            await body(window, toasts, announcer);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task AToastIsShownInsteadOfTheAnnouncementAndTheCountChanges() => WithWindow((window, toasts, announcer) => {
        window.Notifications.Post(new Notification { Message = "Done." });

        toasts.Messages.Should().Equal("Done.");
        announcer.Messages.Should().BeEmpty();
        window.GetStatusText(StatusBarField.Notifications).Should().Be("1 notification");
        window.PanelSplitter.IsPaneShown.Should().BeFalse();
        Window.FindFocus().Should().BeSameAs(window.Editor);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ActivatingItBringsTheWindowForwardOnThePageWithItSelected() => WithWindow(async (window, toasts, announcer) => {
        var broughtForward = 0;
        window.BringForward = () => broughtForward++;
        Notification older = new() { Message = "Older." };
        window.Notifications.Post(older);
        window.Notifications.Post(new Notification { Message = "Newer." });

        toasts.Activate(0);

        await Gui.WaitUntil(() => window.NotificationsPane.List is { HasFocus: true });
        broughtForward.Should().Be(1);
        window.PanelSplitter.IsPaneShown.Should().BeTrue();
        window.BottomPane.Current!.Name.Should().Be(NotificationsPane.PageName);
        window.NotificationsPane.Selected.Should().BeSameAs(older);
        announcer.Messages.Should().BeEmpty("the list reads it");

        // Dismissed since: the newest is selected instead.
        window.Notifications.Dismiss(older);
        toasts.Activate(0);
        window.NotificationsPane.Selected!.Message.Should().Be("Newer.");
    });

    [Fact]
    public Task ActivatingItUnderAModalDialogLeavesTheDialogTheFocus() => WithWindow(async (window, toasts, _) => {
        window.Notifications.Post(new Notification { Message = "Done." });
        using Dialog dialog = new(window, "Test");
        Button button = new(dialog, "&Button");
        bool? hadFocus = null;
        Application.Post(() => {
            button.SetFocus();
            toasts.Activate(0);
            hadFocus = button.HasFocus;
            dialog.EndModal(StandardId.Ok);
        });

        dialog.ShowModal();

        hadFocus.Should().BeTrue();
        window.PanelSplitter.IsPaneShown.Should().BeFalse();
        await Task.CompletedTask;
    });

    [Fact]
    public void FindsTheInstallersShortcutForEveryUserFirstThenTheUsersOwn() {
        var common = Path.Combine(CommonPrograms, App.ToastShortcutPath);
        var own = Path.Combine(UserPrograms, App.ToastShortcutPath);

        ToastShortcut.Find(CommonPrograms, UserPrograms, _ => true).Should().Be(common);
        ToastShortcut.Find(CommonPrograms, UserPrograms, path => path == own).Should().Be(own);
        ToastShortcut.Find(CommonPrograms, UserPrograms, _ => false).Should().BeNull("wxWidgets would make a missing one");
        ToastShortcut.Find("", UserPrograms, _ => true).Should().Be(own, "a relative path is never given");
        ToastShortcut.Find("", "", _ => true).Should().BeNull();
        App.ToastShortcutPath.Should().Be(@"Oire\Stilion.lnk");
        App.AppUserModelId.Should().Be("Oire.Stilion");
    }

    // Nothing is asked of wxWidgets.
    [Fact]
    public void WithNoShortcutThereIsNoPresenter() =>
        WithFolder(folder => ToastPresenter.Create(null, new AppFolders(folder, folder)).Should().BeNull());

    // No notification is shown: Windows is only asked whether it could.
    [Fact]
    public Task WithTheInstallersShortcutThereIsAPresenter() => Gui.Run(() => WithFolder(folder => {
        var installed = Path.Combine(folder, "Stilion.lnk");
        InnoShortcut.Write(installed, App.AppUserModelId);
        var before = File.ReadAllBytes(installed);
        AppFolders folders = new(folder, folder);
        // Left by a Stilion that ended while it was made.
        File.WriteAllText(Path.Combine(folders.Local, ToastPresenter.OwnShortcutName), "");

        NotificationMessage.MswUseToasts(installed, App.AppUserModelId).Should().BeFalse(
            "wxWidgets can't read what Inno Setup writes; once it can, ToastPresenter.Create gives it this shortcut itself"
        );
        using var presenter = ToastPresenter.Create(installed, folders);

        presenter.Should().NotBeNull("Windows notifications work in the installed Stilion");
        File.ReadAllBytes(installed).Should().Equal(before);
        Directory.EnumerateFileSystemEntries(folders.Local).Should().BeEmpty("the shortcut made for wxWidgets goes at once");
    }));

    /// <summary>Runs <paramref name="body"/> with a new temporary folder, and deletes it.</summary>
    private static void WithFolder(Action<string> body) {
        var folder = Directory.CreateTempSubdirectory("stilion-toasts-").FullName;
        try {
            body(folder);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }
}
