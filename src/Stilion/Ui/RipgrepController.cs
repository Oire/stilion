using System.Globalization;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Notifications;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui.Commands;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// The ripgrep every window searches with, as the user meets it when it's missing: the one notification of that,
/// whichever window or command found it out (<see cref="TellMissing"/>), the download its button starts, on the status
/// bar of the window it was pressed in, and how that ended.
/// </summary>
/// <remarks>
/// Nothing is downloaded unless the user presses that button. Every member must be called on the GUI thread.
/// </remarks>
internal sealed class RipgrepController: IDisposable {
    /// <summary>The key of the notification, so a failed download's takes the place of the first.</summary>
    internal const string NotificationKey = "ripgrep";

    /// <summary>ripgrep's id in <c>tools.json</c>.</summary>
    internal const string ToolId = "ripgrep";

    /// <summary>
    /// How many percent are between two texts on the status bar: a screen reader may read each change there.
    /// </summary>
    private const int ShownStep = 10;

    private readonly ToolDownloader downloader;
    private readonly NotificationCenter notifications;
    private readonly ILogger logger = Log.ForContext<RipgrepController>();

    /// <summary>The notification posted last; it may be gone since.</summary>
    private Notification? posted;

    /// <summary>What stops the download under way; null while there is none.</summary>
    private CancellationTokenSource? downloading;

    /// <summary>The window the download was asked for in last, which shows how far it is.</summary>
    private MainWindow? asking;

    private int percent;

    /// <param name="downloader">What downloads it.</param>
    /// <param name="notifications">Where the user is told that it's missing.</param>
    /// <param name="locator">What finds it; null for one that knows the place <paramref name="downloader"/> puts it in.</param>
    public RipgrepController(ToolDownloader downloader, NotificationCenter notifications, RipgrepLocator? locator = null) {
        ArgumentNullException.ThrowIfNull(downloader);
        ArgumentNullException.ThrowIfNull(notifications);

        this.downloader = downloader;
        this.notifications = notifications;
        Locator = locator ?? new RipgrepLocator(downloader.GetFolder(ToolId));
    }

    /// <summary>
    /// What finds ripgrep for every search. It looks again each time, so a copy downloaded meanwhile is found.
    /// </summary>
    public RipgrepLocator Locator { get; }

    /// <summary>
    /// A search, or a list of files, the user asked for in <paramref name="window"/> found no ripgrep
    /// (<see cref="Engine.Workspaces.WorkspaceError.ToolMissing"/>): posts the notification that offers to download it.
    /// While that one is listed still, the same is only said again, and during the download how far that is, so what the
    /// user asked for never ends in silence.
    /// </summary>
    public void TellMissing(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        if (downloading is not null) {
            ShowIn(window);
        } else if (posted is not null && notifications.Contains(posted)) {
            window.Say(FailureMessages.RipgrepMissing);
        } else {
            Post(
                FailureMessages.RipgrepMissing,
                // TRANSLATORS: A button of the notification that ripgrep, the program that searches the files, is missing.
                _("Download &Ripgrep"),
                NotificationSeverity.Warning
            );
        }
    }

    /// <summary>A search found ripgrep: the notification that it's missing, if there is one, goes, silently.</summary>
    public void NoteFound() {
        if (posted is not null) {
            notifications.Dismiss(posted);
            posted = null;
        }
    }

    /// <summary>
    /// Escape in <paramref name="window"/>: stops the download it shows, and says so. The notification stays, to
    /// download it another time.
    /// </summary>
    /// <returns>Whether the window showed one.</returns>
    public bool CancelDownload(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        if (downloading is not { } current || !ReferenceEquals(asking, window)) {
            return false;
        }

        // First: what waits for the download goes on as it's canceled.
        downloading = null;
        asking = null;
        current.Cancel();
        window.Say(_("The download was canceled."));
        return true;
    }

    /// <summary>The notification's button, pressed in <paramref name="window"/>; during a download, only says how far it is.</summary>
    internal async Task DownloadAsync(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        if (downloading is not null) {
            ShowIn(window);
            return;
        }

        using CancellationTokenSource current = new();
        downloading = current;
        percent = 0;
        ShowIn(window);
        ToolDownloadError? failure = null;
        try {
            // It may have come since, from another copy of Stilion or by hand.
            if (!await IsThereAsync()) {
                await downloader.DownloadAsync(ToolId, new Progress<int>(now => OnProgress(current, now)), current.Token);
                if (!await IsThereAsync()) {
                    logger.Error("ripgrep was downloaded into {Folder}, and isn't there", downloader.GetFolder(ToolId));
                    failure = ToolDownloadError.Other;
                }
            }
        } catch (OperationCanceledException) when (current.IsCancellationRequested) {
            return;
        } catch (ToolDownloadException error) {
            // The downloader logged it.
            failure = error.Error;
        } finally {
            // Canceled, both may be a later download's by now.
            if (ReferenceEquals(downloading, current)) {
                // The user may have closed the window, but not Stilion.
                window = asking is { IsOpen: true } ? asking : notifications.ActiveWindow as MainWindow ?? window;
                downloading = null;
                asking = null;
            }
        }

        // Canceled just as it ended: the user was told so.
        if (current.IsCancellationRequested) {
            return;
        }

        if (failure is { } reason) {
            if (window.IsOpen) {
                window.ShowMessage(String.Empty);
            }

            TellFailed(reason);
            return;
        }

        NoteFound();
        if (window.IsOpen) {
            // TRANSLATORS: Said and shown once ripgrep, the program that searches the files, is downloaded.
            window.Say(_("Ripgrep is ready. Search again."));
        }
    }

    /// <summary>
    /// The download failed for <paramref name="reason"/>: a notification that offers another try takes the place of the
    /// one before.
    /// </summary>
    internal void TellFailed(ToolDownloadError reason) =>
        // TRANSLATORS: A button of the notification that a download failed.
        Post(FailureMessages.DownloadRipgrep(reason), _("&Try Again"), NotificationSeverity.Error);

    /// <summary>Stops a download under way, as the last window closes.</summary>
    public void Dispose() {
        downloading?.Cancel();
        downloader.Dispose();
    }

    private Task<bool> IsThereAsync() => Task.Run(() => Locator.Locate().Path is not null);

    /// <summary>Has <paramref name="window"/> show how far the download is from now on, and says it.</summary>
    private void ShowIn(MainWindow window) {
        if (asking is { IsOpen: true } earlier && !ReferenceEquals(earlier, window)
            && earlier.GetStatusText(StatusBarField.Message) == ProgressText) {
            earlier.ShowMessage(String.Empty);
        }

        asking = window;
        window.Say(ProgressText);
    }

    private void OnProgress(CancellationTokenSource current, int now) {
        // Progress may still come once the download has ended.
        if (!ReferenceEquals(downloading, current) || now / ShownStep == percent / ShownStep) {
            return;
        }

        percent = now / ShownStep * ShownStep;
        if (asking is { IsOpen: true } window) {
            window.ShowMessage(ProgressText);
        }
    }

    private string ProgressText =>
        // TRANSLATORS: Said and shown while ripgrep, the program that searches the files, downloads: {0} is how much of it
        // has arrived, such as 50%, and {1} the Esc key.
        _(
            "Downloading ripgrep: {0}. Press {1} to cancel.",
            (percent / 100.0).ToString("P0", CultureInfo.CurrentCulture),
            KeyNames.Show("Esc")
        );

    /// <summary>Posts the notification, its one button named <paramref name="label"/>, which downloads ripgrep.</summary>
    private void Post(string message, string label, NotificationSeverity severity) {
        posted = new Notification {
            Key = NotificationKey,
            Message = message,
            Severity = severity,
            // It stays listed until ripgrep is there: the user may cancel the download.
            Actions = [new NotificationAction(label, DownloadInActiveWindow, dismisses: false)],
        };
        notifications.Post(posted);
    }

    private async void DownloadInActiveWindow() {
        if (notifications.ActiveWindow is MainWindow { IsOpen: true } window) {
            await DownloadAsync(window);
        }
    }
}
