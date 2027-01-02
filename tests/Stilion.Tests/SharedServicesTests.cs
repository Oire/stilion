using AwesomeAssertions;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Notifications;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tools;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests;

/// <summary>
/// What <see cref="Program"/> gives every window: the two check boxes of Settings that say whether Stilion looks for
/// updates and shows Windows notifications, each in force at once, and a copy run apart, which does neither.
/// </summary>
public sealed class SharedServicesTests: IDisposable {
    private readonly string root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", "shared-" + Guid.NewGuid().ToString("N"));
    private readonly AppFolders folders;
    private readonly SettingsService settings;
    private readonly FakeToastPresenter toasts = new();
    private readonly FakeUpdateService updates = new();
    private readonly ManualDelayTimer timer = new();
    private readonly ManualClock clock = new();
    private readonly FakeNotificationWindow window = new();

    public SharedServicesTests() {
        folders = new AppFolders(Path.Combine(root, "Roaming"), Path.Combine(root, "Local"));
        settings = new SettingsService(folders);
    }

    public void Dispose() => FolderDeleter.Delete(root);

    private SharedServices Create(bool isSeparateInstance = false, bool keepsSession = true) {
        SharedServices shared = new(
            folders,
            settings,
            isSeparateInstance,
            keepsSession,
            () => isSeparateInstance ? throw new InvalidOperationException("Asked for Windows notifications.") : toasts,
            () => isSeparateInstance ? throw new InvalidOperationException("Asked for updates.") : updates,
            FakeAssociationRegistry.CreateService(),
            timer,
            clock
        );
        shared.Notifications.IsAppActive = static () => false;
        shared.Notifications.Add(window);
        return shared;
    }

    private void SetToasts(bool isOn) =>
        settings.Update(settings.Current with { Notifications = settings.Current.Notifications with { Toasts = isOn } });

    private void SetCheck(bool isOn) =>
        settings.Update(settings.Current with { Updates = settings.Current.Updates with { CheckAutomatically = isOn } });

    /// <summary>A day passes, and what it brings has happened.</summary>
    private async Task PassADay() {
        clock.Now += TimeSpan.FromDays(1);
        var starts = timer.Starts;
        timer.Fire().Should().BeTrue();
        await Gui.WaitUntil(() => timer.Starts > starts);
    }

    [Fact]
    public Task TheSettingTurnsWindowsNotificationsOffAndOnAtOnce() => Gui.Run(() => {
        using var shared = Create();

        shared.Notifications.Post(new Notification { Message = "One." });
        SetToasts(false);
        shared.Notifications.Post(new Notification { Message = "Two." });
        SetToasts(true);
        shared.Notifications.Post(new Notification { Message = "Three." });

        toasts.Messages.Should().Equal("One.", "Three.");
        window.Announcer.Messages.Should().Equal("Two.");
    });

    [Fact]
    public Task TheSettingTurnsTheDailyCheckOffAndOnAtOnce() => Gui.Run(async () => {
        using var shared = Create();
        await shared.StartAsync(Task.CompletedTask);

        await PassADay();
        updates.Checks.Should().Be(1);
        SetCheck(false);
        await PassADay();
        await PassADay();
        updates.Checks.Should().Be(1, "the user turned it off");
        SetCheck(true);
        await PassADay();
        updates.Checks.Should().Be(2);
    });

    [Fact]
    public Task ACopyRunApartShowsNoWindowsNotificationAndLooksForNoUpdate() => Gui.Run(async () => {
        using var shared = Create(isSeparateInstance: true);

        await shared.StartAsync(Task.CompletedTask);
        shared.Notifications.Post(new Notification { Message = "One." });

        shared.Updates.Should().BeNull();
        timer.IsRunning.Should().BeFalse();
        toasts.Messages.Should().BeEmpty();
        window.Announcer.Messages.Should().Equal("One.");
        var version = ToolManifest.Embedded.GetTool("ripgrep").Version;
        shared.Ripgrep.Locator.Locate().LookedAt.Should().Contain(
            Path.Combine(folders.GetToolFolder("ripgrep", version), "rg.exe"),
            "it searches as any other copy does"
        );
    });

    // Another copy runs, but didn't answer: this one could lose what isn't saved.
    [Fact]
    public Task ACopyThatKeepsNoSessionLooksForUpdatesOnlyWhenAsked() => Gui.Run(async () => {
        updates.LastAttempt = new UpdateAttempt(new Version(1, 0, 0, 250), IsInstalled: true);
        using var shared = Create(keepsSession: false);

        await shared.StartAsync(Task.CompletedTask);

        shared.Updates.Should().NotBeNull();
        timer.IsRunning.Should().BeFalse();
        updates.LastAttempt.Should().NotBeNull("the copy that keeps the session tells of it");
    });

    [Fact]
    public Task NothingStartsBeforeEveryWindowIsBackAndThenTheLastUpdateIsTold() => Gui.Run(async () => {
        updates.LastAttempt = new UpdateAttempt(new Version(1, 0, 0, 250), IsInstalled: false);
        using var shared = Create();
        TaskCompletionSource restored = new();

        var starting = shared.StartAsync(restored.Task);
        timer.IsRunning.Should().BeFalse();
        toasts.Messages.Should().BeEmpty();
        restored.SetResult();
        await starting;

        timer.LastDelay.Should().Be(UpdateScheduler.FirstDelay);
        toasts.Messages.Should().Equal("The update to Stilion 1.0.0.250 wasn't installed.");
    });

    [Fact]
    public Task ItEndsWithTheLastWindow() => Gui.Run(() => {
        Create().Dispose();

        timer.IsDisposed.Should().BeTrue();
    });
}
