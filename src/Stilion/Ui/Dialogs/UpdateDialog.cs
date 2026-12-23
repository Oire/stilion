using System.Globalization;
using Oire.Stilion.Services;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Tells of a new version, with its release notes in a read-only field, and Install, Remind Me Later and Skip This
/// Version. Install downloads the installer, its progress in a labeled bar, then has it started; whoever showed the
/// dialog closes Stilion once <see cref="IsInstallerStarted"/> says so. Escape and the close button are Remind Me
/// Later, which is Cancel Download, and says so, while the installer downloads. Enter in the notes is Install, the
/// default button, as in any other dialog.
/// </summary>
/// <remarks>
/// <para>
/// The focus stays where it is through all of it. While the installer downloads, Install stays available and says how
/// much has arrived, since disabling the button that has the focus would leave the user nowhere. By itself the dialog
/// says each quarter, never every percent.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class UpdateDialog: Dialog {
    /// <summary>How far apart the percentages said by themselves are.</summary>
    internal const int AnnouncedStep = 25;

    /// <summary>The release notes' smallest size, in characters and lines.</summary>
    private static readonly Size NotesSize = new(60, 12);

    private readonly IUpdateService updates;
    private readonly UpdateInfo update;
    private readonly Func<DownloadedUpdate, Task<InstallOutcome>> install;
    private readonly IAnnouncer announcer;
    private readonly ILogger logger = Log.ForContext<UpdateDialog>();

    /// <summary>What cancels the download under way; null when there's none.</summary>
    private CancellationTokenSource? download;

    /// <summary>Whether the installer is being started, which can't be taken back from here.</summary>
    private bool isStarting;

    private int announced;

    /// <summary>Creates the dialog over <paramref name="parent"/>.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="updates">What downloads the update.</param>
    /// <param name="update">The update.</param>
    /// <param name="installedVersion">This copy's version.</param>
    /// <param name="install">Keeps the session and starts the installer downloaded, which it takes over.</param>
    /// <param name="announcer">Says how the download goes.</param>
    public UpdateDialog(
        Window parent,
        IUpdateService updates,
        UpdateInfo update,
        string installedVersion,
        Func<DownloadedUpdate, Task<InstallOutcome>> install,
        IAnnouncer announcer
    ) : base(parent, _("Update Available"), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrEmpty(installedVersion);
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(announcer);

        this.updates = updates;
        this.update = update;
        this.install = install;
        this.announcer = announcer;
        ShowError = message =>
            MessageBox.Show(message, App.Name, MessageDialogStyle.Ok | MessageDialogStyle.IconError, this);

        MessageText = new StaticText(
            this,
            // TRANSLATORS: {0} is the new version's number, {1} the number of the version in use.
            _("Stilion {0} is available. You have {1}.", update.Version.ToString(), installedVersion)
        );
        // TRANSLATORS: What changed in the new version.
        NotesLabel = new StaticText(this, _("&Release notes:"));
        Notes = new TextCtrl(
            this,
            update.ReleaseNotes.Length > 0 ? update.ReleaseNotes : _("This version has no release notes."),
            style: TextCtrlStyle.ReadOnly | TextCtrlStyle.MultiLine
        );
        Notes.EnableFocusFromKeyboard();
        ClipboardHandler.AttachToField(Notes);
        Notes.MinSize = new Size(
            GetTextExtent(new string('x', NotesSize.Width)).Width,
            GetTextExtent("x").Height * NotesSize.Height
        );
        // Just before the bar, which takes its name from it. The longer of its two texts first, for its room.
        ProgressLabel = new StaticText(this, StartingText);
        Progress = new Gauge(this, 100);
        // Its own, before the buttons, which carry their labels themselves.
        PermissionNote = updates.NeedsAdministrator
            // TRANSLATORS: "It" is the update: Windows asks whether the installer may change the computer.
            ? new StaticText(this, _("Windows will ask for permission to install it."))
            : null;
        // TRANSLATORS: A button: installs the new version of Stilion.
        InstallButton = new Button(this, _("&Install"));
        LaterButton = new Button(this, LaterText);
        // TRANSLATORS: A button: Stilion doesn't tell of this version again.
        SkipButton = new Button(this, _("S&kip This Version"));
        InstallButton.Click += async (_, _) => await InstallAsync();
        LaterButton.Click += (_, _) => Leave();
        SkipButton.Click += (_, _) => Skip();
        InstallButton.SetDefault();
        // wxWidgets keeps Enter for a field of several lines, though this one takes no line break. A key held since
        // it opened the dialog installs nothing.
        Notes.KeyDown += async (_, e) => {
            if (e.KeyCode is not (KeyCode.Return or KeyCode.NumpadEnter) || e.HasAnyModifiers) {
                e.Skip();
            } else if (!e.IsAutoRepeat) {
                await InstallAsync();
            }
        };
        EscapeId = LaterButton.Id;

        var border = FromDip(10);
        var sides = Direction.Left | Direction.Right | Direction.Top;
        BoxSizer buttons = new(Orientation.Horizontal);
        // Room for either of its labels, so the buttons after it stay where they are.
        LaterButton.Label = CancelText;
        var cancelWidth = LaterButton.BestSize.Width;
        LaterButton.Label = LaterText;
        LaterButton.MinSize = new Size(Math.Max(cancelWidth, LaterButton.BestSize.Width), -1);
        foreach (var button in (Button[])[InstallButton, LaterButton, SkipButton]) {
            buttons.Add(button, new SizerFlags().Border(Direction.Right, border));
        }

        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(MessageText, new SizerFlags().Border(sides, border));
        sizer.Add(NotesLabel, new SizerFlags().Border(sides, border));
        sizer.Add(Notes, new SizerFlags(1).Expand().Border(sides, border));
        sizer.Add(ProgressLabel, new SizerFlags().Border(sides, border));
        sizer.Add(Progress, new SizerFlags().Expand().Border(sides, border));
        if (PermissionNote is not null) {
            sizer.Add(PermissionNote, new SizerFlags().Border(sides, border));
        }

        sizer.Add(buttons, new SizerFlags().Border(Direction.All, border));
        Sizer = sizer;
        // Their room is there from the start, so nothing moves as they come.
        Fit();
        ProgressLabel.Label = ProgressText;
        ProgressLabel.Hide();
        Progress.Hide();
        Layout();
        MinSize = Size;
        CenterOnParent();
        Notes.SetFocus();
    }

    /// <summary>Whether the installer runs and waits for Stilion to close.</summary>
    public bool IsInstallerStarted { get; private set; }

    /// <summary>Whether the user chose to skip this version.</summary>
    public bool IsSkipped { get; private set; }

    /// <summary>The two versions.</summary>
    internal StaticText MessageText { get; }

    /// <summary>The label of <see cref="Notes"/>.</summary>
    internal StaticText NotesLabel { get; }

    /// <summary>The release notes, read-only, which have the focus first.</summary>
    internal TextCtrl Notes { get; }

    /// <summary>The label of <see cref="Progress"/>, hidden with it.</summary>
    internal StaticText ProgressLabel { get; }

    /// <summary>How much of the installer has arrived, in percent; hidden until Install.</summary>
    internal Gauge Progress { get; }

    /// <summary>Says that Windows will ask for permission; null when it won't.</summary>
    internal StaticText? PermissionNote { get; }

    /// <summary>Install, the default button.</summary>
    internal Button InstallButton { get; }

    /// <summary>Remind Me Later, or Cancel Download while the installer downloads, which Escape presses.</summary>
    internal Button LaterButton { get; }

    /// <summary>Skip This Version.</summary>
    internal Button SkipButton { get; }

    /// <summary>Says why the update wasn't installed; tests replace it, since the message box waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// What Install does: downloads the installer and has it started, or says why it couldn't, the dialog staying
    /// open. While that goes on, it says how far it has come.
    /// </summary>
    internal async Task InstallAsync() {
        if (download is not null || isStarting) {
            Announce(isStarting ? StartingText : PercentText(Progress.Value));
            return;
        }

        using CancellationTokenSource source = new();
        download = source;
        ShowProgress();
        Announce(_("Downloading the update."));
        string? problem;
        try {
            var downloaded = await updates.DownloadAsync(update, new Progress<int>(OnProgress), source.Token);
            download = null;
            if (IsDisposed || source.IsCancellationRequested) {
                downloaded?.Dispose();
                return;
            }

            problem = downloaded is null
                ? _("Stilion couldn't download the update, or it wasn't signed by Oire. Nothing was installed.")
                : await StartInstallerAsync(downloaded);
        } catch (OperationCanceledException) {
            return;
        } catch (Exception error) when (error is not OutOfMemoryException) {
            logger.Error(error, "Installing the update {Version} failed", update.Version);
            problem = NotStartedText;
        } finally {
            download = null;
            isStarting = false;
        }

        if (IsDisposed) {
            return;
        }

        if (problem is null) {
            IsInstallerStarted = true;
            Finish(InstallButton);
            return;
        }

        HideProgress();
        ShowError(problem);
    }

    private static string LaterText =>
        // TRANSLATORS: A button: does nothing now, and Stilion tells of the new version again another day.
        _("Remind Me &Later");

    private static string CancelText =>
        // TRANSLATORS: A button, in place of Remind Me Later while the update downloads: stops it and closes the window.
        _("&Cancel Download");

    private static string ProgressText => _("Download progress:");

    private static string StartingText =>
        // TRANSLATORS: Said and shown while Windows starts the installer of the new version.
        _("Starting the installer. Stilion will close, then open again.");

    private static string NotStartedText => _("The installer didn't start, so Stilion stays open. Nothing was installed.");

    private static string PercentText(int percent) =>
        // TRANSLATORS: Said while the update downloads; {0} is a percentage, such as 50%.
        _("{0} downloaded.", (percent / 100.0).ToString("P0", CultureInfo.CurrentCulture));

    /// <summary>Has the installer started.</summary>
    /// <returns>Why it wasn't; null when it runs.</returns>
    private async Task<string?> StartInstallerAsync(DownloadedUpdate downloaded) {
        isStarting = true;
        // The last of it may not have been told yet.
        Progress.Value = 100;
        ProgressLabel.Label = StartingText;
        Layout();
        Announce(StartingText);
        return await install(downloaded) switch {
            InstallOutcome.Started => null,
            InstallOutcome.SessionNotKept =>
                _("Stilion couldn't keep your unsaved changes for its next start, so it didn't install the update. Save your files, start Stilion again, and try once more."),
            _ => NotStartedText,
        };
    }

    /// <summary>Remind Me Later, Escape and the close button: closes, canceling a download under way.</summary>
    private void Leave() {
        if (isStarting) {
            Announce(StartingText);
            return;
        }

        download?.Cancel();
        Finish(LaterButton);
    }

    private void Skip() {
        IsSkipped = true;
        Finish(SkipButton);
    }

    private void OnProgress(int percent) {
        // Progress may still come once the download has ended.
        if (IsDisposed || download is null || percent <= Progress.Value) {
            return;
        }

        Progress.Value = percent;
        if (percent < 100 && percent / AnnouncedStep > announced / AnnouncedStep) {
            announced = percent;
            Announce(PercentText(percent));
        }
    }

    private void ShowProgress() {
        announced = 0;
        Progress.Value = 0;
        ProgressLabel.Label = ProgressText;
        ProgressLabel.Show();
        Progress.Show();
        LaterButton.Label = CancelText;
        // A hidden or disabled button never keeps the focus.
        if (SkipButton.HasFocus) {
            InstallButton.SetFocus();
        }

        SkipButton.IsEnabled = false;
        Layout();
    }

    private void HideProgress() {
        ProgressLabel.Hide();
        Progress.Hide();
        LaterButton.Label = LaterText;
        SkipButton.IsEnabled = true;
        Layout();
    }

    private void Announce(string message) => announcer.Announce(message, AnnouncementPriority.Medium);

    private void Finish(Button button) {
        if (IsModal) {
            EndModal(button.Id);
        } else {
            Hide();
        }
    }
}
