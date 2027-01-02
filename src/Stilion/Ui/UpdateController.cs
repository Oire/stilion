using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// The app's updates as the user meets them, one controller for every window: Help, Check for Updates; the
/// notification of a version found in the background; the <see cref="UpdateDialog"/>; closing Stilion once an
/// installer waits for it, the session kept first; and how that ended, once Stilion is open again.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class UpdateController {
    /// <summary>The key of the notification, so a newer version's takes its place.</summary>
    internal const string NotificationKey = "update";

    private readonly IUpdateService updates;
    private readonly SettingsService settings;
    private readonly NotificationCenter notifications;
    private readonly ILogger logger = Log.ForContext<UpdateController>();

    /// <summary>The version last told of in a notification, and that notification.</summary>
    private (Version Version, Notification Notification)? offered;

    /// <summary>The window Check for Updates was run in last, which gets the answer; null while none waits for one.</summary>
    private MainWindow? asking;

    /// <summary>What stops the check <see cref="asking"/> waits for; null while there is none.</summary>
    private CancellationTokenSource? checking;

    private bool isShowing;

    /// <param name="updates">What finds, downloads and starts updates.</param>
    /// <param name="settings">Keeps the version the user skipped.</param>
    /// <param name="notifications">Where a version found in the background is told of.</param>
    public UpdateController(IUpdateService updates, SettingsService settings, NotificationCenter notifications) {
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(notifications);

        this.updates = updates;
        this.settings = settings;
        this.notifications = notifications;
    }

    /// <summary>Shows the dialog and waits for the user; tests replace it.</summary>
    internal Action<UpdateDialog> ShowDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// Whether the user works in this window itself, rather than in another one, a dialog or another program; tests
    /// replace it, since theirs never have the foreground.
    /// </summary>
    internal Func<MainWindow, bool> IsInUse { get; set; } = static window =>
        Oire.Stilion.Notifications.NativeMethods.IsForeground(window.NativeHandle);

    /// <summary>
    /// The background check: a new version the user hasn't skipped is told of in a notification, and everything
    /// else says nothing.
    /// </summary>
    /// <returns>Whether the check worked.</returns>
    public async Task<bool> CheckInBackgroundAsync() {
        var result = await updates.CheckAsync();
        if (result.Update is { } update) {
            if (update.Version.ToString() == settings.Current.Updates.SkippedVersion) {
                logger.Information("Not telling of the update {Version}: the user skipped it", update.Version);
            } else {
                Offer(update);
            }
        }

        return result.Outcome != UpdateCheckOutcome.Failed;
    }

    /// <summary>
    /// Help, Check for Updates in <paramref name="window"/>: shows a new version, skipped or not, or says that there
    /// is none, or that the check failed. The answer may take a while. Run again meanwhile, in this window or another,
    /// it asks nothing more, and the last window it was run in gets the answer, or cancels it
    /// (<see cref="CancelCheck"/>). When the user has gone to another window, program or dialog, or closed the window, a
    /// new version waits in a notification instead of taking the focus.
    /// </summary>
    public async Task CheckAsync(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        if (asking is { } earlier && !ReferenceEquals(earlier, window) && earlier.IsOpen
            && earlier.GetStatusText(StatusBarField.Message) == CheckingText) {
            // Its answer goes to the other window.
            earlier.ShowMessage(String.Empty);
        }

        asking = window;
        window.Say(CheckingText);
        if (checking is not null) {
            return;
        }

        using CancellationTokenSource current = new();
        checking = current;
        UpdateCheckResult result;
        try {
            result = await updates.CheckAsync(current.Token);
        } catch (OperationCanceledException) when (current.IsCancellationRequested) {
            return;
        } finally {
            // Canceled, both may be a later check's by now.
            if (ReferenceEquals(checking, current)) {
                // Another window may have asked since.
                window = asking;
                asking = null;
                checking = null;
            }
        }

        // Canceled just as the answer came: the user was told so.
        if (current.IsCancellationRequested) {
            return;
        }

        var isOpen = window.IsOpen;
        if (result.Update is { } update) {
            if (isOpen) {
                window.ShowMessage(String.Empty);
            }

            if (isOpen && IsInUse(window) && window.CanShowDialog) {
                Show(window, update);
            } else {
                Offer(update, isAsked: true);
            }

            return;
        }

        // The user closed the window, but not Stilion, and still waits.
        var told = isOpen ? window : notifications.ActiveWindow as MainWindow;
        if (told is not null && told.IsOpen) {
            told.Say(result.Outcome == UpdateCheckOutcome.UpToDate
                ? _("Stilion is up to date.")
                : _("Stilion couldn't check for updates. Try again later."));
        }
    }

    /// <summary>
    /// Escape in <paramref name="window"/>: ends the check it waits for, and says so. Run again, Check for
    /// Updates then starts another.
    /// </summary>
    /// <returns>Whether the window waited for one.</returns>
    public bool CancelCheck(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        if (checking is not { } current || !ReferenceEquals(asking, window)) {
            return false;
        }

        // First: what waits for the check goes on as it's canceled.
        checking = null;
        asking = null;
        current.Cancel();
        window.Say(_("The check for updates was canceled."));
        return true;
    }

    /// <summary>
    /// Once Stilion is open again after an update, tells in a notification that it's installed, or that it isn't,
    /// which nothing else says: the installer shows no message, and opens Stilion either way.
    /// </summary>
    public void TellOfLastAttempt() {
        if (updates.TakeLastAttempt() is not { } attempt) {
            return;
        }

        if (attempt.IsInstalled) {
            notifications.Post(new Notification {
                Key = NotificationKey,
                // TRANSLATORS: A notification; {0} is the number of the version in use now.
                Message = _("Stilion was updated to {0}.", attempt.Version.ToString()),
            });
            return;
        }

        Post(
            attempt.Version,
            // TRANSLATORS: A notification, once Stilion is open again; {0} is the number of the version that the
            // installer couldn't install.
            _("The update to Stilion {0} wasn't installed.", attempt.Version.ToString()),
            // Where it is and its signature aren't kept: it's looked for again, then shown.
            async () => {
                if (notifications.ActiveWindow is MainWindow window && window.IsOpen) {
                    await CheckAsync(window);
                }
            },
            NotificationSeverity.Error
        );
    }

    /// <summary>
    /// Shows <paramref name="update"/> over <paramref name="window"/>, and does what the user chose: skips the
    /// version, or closes Stilion for the installer that waits.
    /// </summary>
    internal void Show(MainWindow window, UpdateInfo update) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(update);
        if (isShowing) {
            return;
        }

        isShowing = true;
        var isSkipped = false;
        var isInstallerStarted = false;
        try {
            // The answer of a server may take long, and the user goes on typing meanwhile.
            window.ShowUnasked(() => {
                using UpdateDialog dialog = new(
                    window,
                    updates,
                    update,
                    AppVersion.Current,
                    downloaded => InstallAsync(window.Session, downloaded),
                    window.Announcer
                );
                ShowDialog(dialog);
                isSkipped = dialog.IsSkipped;
                isInstallerStarted = dialog.IsInstallerStarted;
            });
        } finally {
            isShowing = false;
        }

        // The focus is back by then, perhaps in the notification that goes as the version is skipped.
        if (isSkipped) {
            Skip(update.Version);
        } else if (isInstallerStarted && window.Session is { } session) {
            // Once the dialog is gone: every window closes, the session written once more.
            Application.Post(async () => await session.ExitAllAsync());
        }
    }

    /// <summary>
    /// Keeps every window's session with its unsaved tabs, then starts the installer. It starts only when all of it
    /// was written, since the installer waits for Stilion to close.
    /// </summary>
    internal async Task<InstallOutcome> InstallAsync(SessionService? session, DownloadedUpdate downloaded) {
        ArgumentNullException.ThrowIfNull(downloaded);

        if (session is null || !session.WriteNow()) {
            logger.Error("Not installing the update {Version}: the session couldn't be kept", downloaded.Update.Version);
            downloaded.Dispose();
            return InstallOutcome.SessionNotKept;
        }

        return await updates.InstallAsync(downloaded) ? InstallOutcome.Started : InstallOutcome.NotStarted;
    }

    /// <summary>
    /// Tells of <paramref name="update"/> in a notification, unless one for that version is there still. When the
    /// user asked (<paramref name="isAsked"/>), a new one takes its place, so the question gets its answer.
    /// </summary>
    internal void Offer(UpdateInfo update, bool isAsked = false) {
        ArgumentNullException.ThrowIfNull(update);
        if (!isAsked
            && offered is { } last
            && last.Version == update.Version
            && notifications.Contains(last.Notification)) {
            return;
        }

        Post(
            update.Version,
            // TRANSLATORS: A notification; {0} is the new version's number.
            _("Stilion {0} is available.", update.Version.ToString()),
            () => ShowInActiveWindow(update),
            NotificationSeverity.Information
        );
    }

    private static string CheckingText =>
        // TRANSLATORS: Said and shown while Stilion asks the server for a new version; {0} is the Esc key.
        _("Checking for updates. Press {0} to cancel.", KeyNames.Show("Esc"));

    /// <summary>Posts a notification about <paramref name="version"/>, with Install and Skip This Version.</summary>
    private void Post(Version version, string message, Action install, NotificationSeverity severity) {
        Notification notification = new() {
            Key = NotificationKey,
            Message = message,
            Severity = severity,
            Actions = [
                // It stays listed: the user may put the dialog off.
                new NotificationAction(_("&Install"), install, dismisses: false),
                new NotificationAction(_("S&kip This Version"), () => Skip(version)),
            ],
        };
        offered = (version, notification);
        notifications.Post(notification);
    }

    /// <summary>Doesn't tell of <paramref name="version"/> again.</summary>
    private void Skip(Version version) {
        var current = settings.Current;
        settings.Update(current with {
            Updates = current.Updates with { SkippedVersion = version.ToString() },
        });
        if (offered is { } last && last.Version == version) {
            notifications.Dismiss(last.Notification);
        }
    }

    /// <summary>The notification's Install: the dialog, over the window the user pressed it in.</summary>
    private void ShowInActiveWindow(UpdateInfo update) {
        if (notifications.ActiveWindow is MainWindow { IsDisposed: false } window) {
            Show(window, update);
        }
    }
}
