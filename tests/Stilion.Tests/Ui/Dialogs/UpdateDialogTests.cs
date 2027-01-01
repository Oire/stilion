using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// The update dialog: what a screen reader finds in it; Install, whose progress the bar tells and Stilion never says, and
/// which never moves the focus; every way it can fail, which leaves the dialog open; and Escape, which cancels a download
/// under way.
/// </summary>
public sealed class UpdateDialogTests {
    private const string Title = "Update Available";
    private const string StartingText = "Starting the installer. Stilion will close, then open again.";

    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    private readonly FakeUpdateService updates = new();
    private readonly CapturingAnnouncer announcer = new();
    private readonly List<string> errors = [];
    private Func<DownloadedUpdate, Task<InstallOutcome>> install = static _ => Task.FromResult(InstallOutcome.Started);

    /// <summary>Runs <paramref name="body"/> with the dialog shown over a frame, both destroyed after it.</summary>
    private Task WithDialog(Func<UpdateDialog, Task> body, string notes = "New\n\n• Faster starts") => Gui.Run(async () => {
        Frame frame = new(null, nameof(UpdateDialogTests));
        try {
            frame.Size = frame.FromDip(new Size(800, 600));
            frame.ShowWithoutActivating();
            using var dialog = CreateDialog(frame, notes);
            dialog.ShowWithoutActivating();
            await body(dialog);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>
    /// Shows the dialog modally, presses Escape in it once <paramref name="isReady"/> said so off the GUI thread, and
    /// checks that this closed it as Remind Me Later. <paramref name="start"/> gets the dialog just before.
    /// </summary>
    private Task PressEscape(Action<UpdateDialog> start, Action isReady) => Gui.Run(async () => {
        Frame frame = new(null, nameof(UpdateDialogTests));
        try {
            frame.Size = frame.FromDip(new Size(800, 600));
            frame.ShowWithoutActivating();
            // Before the dialog is made: only a window that comes later counts.
            var press = DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, Title, null, _ => isReady());
            using var dialog = CreateDialog(frame, "New");
            start(dialog);

            dialog.ShowModal().Should().Be(dialog.LaterButton.Id);

            (await press).Should().BeTrue();
            dialog.IsSkipped.Should().BeFalse();
            dialog.IsInstallerStarted.Should().BeFalse();
        } finally {
            frame.Destroy();
        }
    });

    private UpdateDialog CreateDialog(Frame frame, string notes) =>
        new(frame, updates, FakeUpdateService.UpdateTo(notes: notes), "1.0.0.33", downloaded => {
            downloaded.Dispose();
            return install(downloaded);
        }, announcer) { ShowError = errors.Add };

    private Task WithDialog(Action<UpdateDialog> body, string notes = "New\n\n• Faster starts") => WithDialog(dialog => {
        body(dialog);
        return Task.CompletedTask;
    }, notes);

    [Fact]
    public Task AScreenReaderFindsEverythingInOrder() {
        updates.NeedsAdministrator = true;
        return WithDialog(dialog => {
            AccessibilityInfo.Of(dialog).Name.Should().Be(Title);
            dialog.MessageText.Label.Should().Be("Stilion 1.0.0.250 is available. You have 1.0.0.33.");
            MsaaChecker.ShouldBe(dialog.Notes, MsaaReader.RoleText, "Release notes:");
            (MsaaReader.ReadState(dialog.Notes.NativeHandle, ObjectId.Client) & MsaaReader.StateReadOnly).Should().NotBe(0);
            dialog.Notes.Value.Should().Be("New\n\n• Faster starts");
            dialog.PermissionNote!.Label.Should().Be("Windows will ask for permission to install it.");
            MsaaChecker.ShouldBe(dialog.InstallButton, MsaaReader.RolePushButton, "Install");
            MsaaChecker.ShouldBe(dialog.LaterButton, MsaaReader.RolePushButton, "Remind Me Later");
            MsaaChecker.ShouldBe(dialog.SkipButton, MsaaReader.RolePushButton, "Skip This Version");
            dialog.Children.Where(child => child is TextCtrl or Button)
                .Should().Equal(dialog.Notes, dialog.InstallButton, dialog.LaterButton, dialog.SkipButton);
            dialog.Notes.HasFocus.Should().BeTrue();
            dialog.Progress.IsShown.Should().BeFalse();
            dialog.ProgressLabel.IsShown.Should().BeFalse();
        });
    }

    [Fact]
    public Task WithNothingToSayItSaysSo() => WithDialog(dialog => {
        dialog.Notes.Value.Should().Be("This version has no release notes.");
        dialog.PermissionNote.Should().BeNull("Windows won't ask for anything");
    }, notes: "");

    [Fact]
    public Task TheProgressIsTheBarsToTellAndMovesNoFocus() => WithDialog(async dialog => {
        TaskCompletionSource<DownloadedUpdate?> finish = new();
        IProgress<int>? progress = null;
        updates.Download = (told, _) => {
            progress = told;
            return finish.Task;
        };
        dialog.InstallButton.SetFocus();

        var installing = dialog.InstallAsync();

        dialog.Progress.IsShown.Should().BeTrue();
        dialog.InstallButton.HasFocus.Should().BeTrue();
        dialog.InstallButton.IsEnabled.Should().BeTrue("a disabled button would leave the focus nowhere");
        dialog.SkipButton.IsEnabled.Should().BeFalse();
        MsaaChecker.ShouldBe(dialog.LaterButton, MsaaReader.RolePushButton, "Cancel Download");
        using WinEventRecorder recorder = new(dialog.Progress.NativeHandle);
        for (var percent = 0; percent <= 60; percent++) {
            progress!.Report(percent);
        }

        await Gui.WaitUntil(() => dialog.Progress.Value == 60);
        var msaa = MsaaReader.Read(dialog.Progress.NativeHandle, ObjectId.Client);
        msaa.Role.Should().Be(MsaaReader.RoleProgressBar);
        msaa.Name.Should().Be("Download progress:");
        msaa.Value.Should().Be("60%");
        await Gui.WaitUntil(() => recorder.Events.Count(static recorded => recorded.EventType == WinEvent.ObjectValueChange) == 60);
        announcer.Messages.Should().Equal("Downloading the update.");

        // Pressed again, Install says what it's doing.
        ButtonClicker.Click(dialog, dialog.InstallButton);
        announcer.Messages.Should().Equal("Downloading the update.", "Downloading the update.");

        progress!.Report(100);
        finish.SetResult(FakeUpdateService.MakeDownloaded(FakeUpdateService.UpdateTo()));
        await installing;

        announcer.Messages.Should().HaveCount(3);
        announcer.Messages[^1].Should().Be(StartingText);
        dialog.IsInstallerStarted.Should().BeTrue();
        dialog.IsShown.Should().BeFalse();
        errors.Should().BeEmpty();
    });

    // The notes have the focus first, and Install is the default button.
    [Fact]
    public Task EnterInTheNotesIsInstall() => WithDialog(async dialog => {
        TaskCompletionSource<DownloadedUpdate?> finish = new();
        updates.Download = (_, _) => finish.Task;

        await KeyPresser.Post(dialog.Notes.NativeHandle, KeyPresser.Return, () => dialog.Progress.IsShown);

        dialog.Notes.HasFocus.Should().BeTrue();
        announcer.Messages.Should().Equal("Downloading the update.");
        finish.SetResult(null);
    });

    // Enter opened the dialog from the list of notifications, and the user holds it still.
    [Theory]
    [InlineData(KeyPresser.Return, true)]
    [InlineData('A', false)]
    public Task AKeyHeldSinceBeforeOrAnotherOneInstallsNothing(int key, bool isHeld) => WithDialog(dialog => {
        // WinUser.h: WM_KEYDOWN, and the bit that says that the key was down already.
        const int KeyDown = 0x0100;
        const int WasDown = 1 << 30;

        InteropMethods.SendMessage(dialog.Notes.NativeHandle, KeyDown, key, isHeld ? WasDown | 1 : 1);

        dialog.Progress.IsShown.Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
    });

    // Disabled, Skip This Version would take the focus with it.
    [Fact]
    public Task ADownloadStartedFromSkipsPlaceLeavesTheFocusOnInstall() => WithDialog(async dialog => {
        TaskCompletionSource<DownloadedUpdate?> finish = new();
        updates.Download = (_, _) => finish.Task;
        dialog.SkipButton.SetFocus();

        var installing = dialog.InstallAsync();

        dialog.InstallButton.HasFocus.Should().BeTrue();
        finish.SetResult(null);
        await installing;
    });

    [Theory]
    [InlineData(false, InstallOutcome.Started, "Stilion couldn't download the update, or it wasn't signed by Oire. Nothing was installed.")]
    [InlineData(true, InstallOutcome.NotStarted, "The installer didn't start, so Stilion stays open. Nothing was installed.")]
    [InlineData(true, InstallOutcome.SessionNotKept, "Stilion couldn't keep your unsaved changes for its next start, so it didn't install the update. Save your files, start Stilion again, and try once more.")]
    public Task AFailureIsSaidAndTheDialogStaysReady(bool isDownloaded, object outcome, string message) => WithDialog(async dialog => {
        updates.Download = (_, _) => Task.FromResult(
            isDownloaded ? FakeUpdateService.MakeDownloaded(FakeUpdateService.UpdateTo()) : null);
        install = _ => Task.FromResult((InstallOutcome)outcome);
        dialog.InstallButton.SetFocus();

        await dialog.InstallAsync();

        errors.Should().Equal(message);
        dialog.IsShown.Should().BeTrue();
        dialog.IsInstallerStarted.Should().BeFalse();
        dialog.InstallButton.HasFocus.Should().BeTrue();
        dialog.SkipButton.IsEnabled.Should().BeTrue();
        dialog.LaterButton.Label.Should().Be("Remind Me &Later");
        dialog.Progress.IsShown.Should().BeFalse();

        await dialog.InstallAsync();
        errors.Should().HaveCount(2, "it can be tried again");
    });

    [Fact]
    public Task AnErrorNobodyExpectedStartsNothingAndIsSaid() => WithDialog(async dialog => {
        updates.Download = (_, _) => throw new InvalidOperationException("It broke.");

        await dialog.InstallAsync();

        errors.Should().Equal("The installer didn't start, so Stilion stays open. Nothing was installed.");
    });

    [Fact]
    public Task WhileTheInstallerStartsItCantBeCanceled() => WithDialog(async dialog => {
        TaskCompletionSource<InstallOutcome> started = new();
        updates.Download = (_, _) => Task.FromResult<DownloadedUpdate?>(FakeUpdateService.MakeDownloaded(FakeUpdateService.UpdateTo()));
        install = _ => started.Task;
        var installing = dialog.InstallAsync();
        await Gui.WaitUntil(() => announcer.Messages.Contains(StartingText));
        dialog.ProgressLabel.Label.Should().Be(StartingText);
        dialog.ProgressLabel.Size.Width.Should().BeGreaterThanOrEqualTo(dialog.ProgressLabel.GetTextExtent(StartingText).Width);
        (dialog.ProgressLabel.Position.X + dialog.ProgressLabel.Size.Width).Should().BeLessThanOrEqualTo(dialog.ClientSize.Width);
        announcer.Clear();

        ButtonClicker.Click(dialog, dialog.LaterButton);
        ButtonClicker.Click(dialog, dialog.InstallButton);

        dialog.IsShown.Should().BeTrue();
        announcer.Messages.Should().Equal(StartingText, StartingText);
        started.SetResult(InstallOutcome.Started);
        await installing;
        dialog.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task SkipThisVersionClosesItAndSaysSo() => WithDialog(dialog => {
        ButtonClicker.Click(dialog, dialog.SkipButton);

        dialog.IsSkipped.Should().BeTrue();
        dialog.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task EscapeIsRemindMeLater() => PressEscape(static _ => { }, static () => { });

    [Fact]
    public async Task EscapeCancelsADownloadUnderWay() {
        using ManualResetEventSlim downloading = new();
        var isCanceled = false;
        updates.Download = async (_, token) => {
            downloading.Set();
            try {
                await Task.Delay(Timeout.Infinite, token);
            } catch (OperationCanceledException) {
                isCanceled = true;
                throw;
            }

            return null;
        };
        install = _ => throw new InvalidOperationException("Nothing may start.");
        Task? installing = null;

        await PressEscape(
            dialog => Application.Post(() => installing = dialog.InstallAsync()),
            () => downloading.Wait(DialogTimeout)
        );

        await installing!.WaitAsync(DialogTimeout, TestContext.Current.CancellationToken);
        isCanceled.Should().BeTrue();
        errors.Should().BeEmpty("the user knows");
    }

    // The user canceled just as the last of it arrived.
    [Fact]
    public Task ADownloadThatEndsAsItsCanceledIsDeletedAndStartsNothing() => WithDialog(async dialog => {
        TaskCompletionSource<DownloadedUpdate?> finish = new();
        updates.Download = (_, _) => finish.Task;
        install = _ => throw new InvalidOperationException("Nothing may start.");
        var installing = dialog.InstallAsync();
        ButtonClicker.Click(dialog, dialog.LaterButton);
        var downloaded = FakeUpdateService.MakeDownloaded(FakeUpdateService.UpdateTo());

        finish.SetResult(downloaded);
        await installing;

        File.Exists(downloaded.FilePath).Should().BeFalse();
        dialog.IsInstallerStarted.Should().BeFalse();
        errors.Should().BeEmpty();
    });
}
