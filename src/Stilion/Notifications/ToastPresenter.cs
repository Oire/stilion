using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Notifications;

/// <summary>
/// Shows Windows notifications (toasts) through WxKit's <see cref="NotificationMessage"/>, for an installed
/// copy alone (<see cref="Create"/>).
/// </summary>
/// <remarks>
/// wxWidgets doesn't free a notification itself, and one that's freed no longer says that it was activated: the
/// last few are kept, the rest freed. Every member must be called on the GUI thread.
/// </remarks>
internal sealed class ToastPresenter: IToastPresenter, IDisposable {
    /// <summary>How many notifications are kept before the oldest is freed.</summary>
    private const int KeptCount = 10;

    /// <summary>The name of the shortcut wxWidgets makes for itself, in the local folder.</summary>
    internal const string OwnShortcutName = "notifications.lnk";

    private readonly ILogger logger = Log.ForContext<ToastPresenter>();
    private readonly Queue<NotificationMessage> shown = new();

    private ToastPresenter() { }

    /// <summary>
    /// Has Windows show toasts as <see cref="App.AppUserModelId"/>'s; call it once, at startup. Null, so
    /// notifications are announced instead, when there is no shortcut, or Windows can't show toasts.
    /// </summary>
    /// <param name="shortcutPath">
    /// The installer's shortcut (<see cref="ToastShortcut.Find()"/>), in full; null when there's none, and
    /// then Windows is never asked, since it would show the notifications of an application it doesn't know.
    /// </param>
    /// <param name="folders">The app's folders: a shortcut is in the local one while this runs.</param>
    /// <remarks>
    /// wxWidgets shows no toasts with the installer's shortcut itself: Inno Setup writes the AppUserModelID in it as a
    /// <c>VT_BSTR</c>, and wxWidgets reads a <c>VT_LPWSTR</c> alone, takes the ID for missing and fails to write it
    /// (wxWidgets/wxWidgets#27619). Windows reads either. wxWidgets only checks the file it's given, so it gets the
    /// path of a missing one outside the Start menu, which it makes, and which goes at once.
    /// </remarks>
    public static ToastPresenter? Create(string? shortcutPath, AppFolders folders) {
        ArgumentNullException.ThrowIfNull(folders);
        if (shortcutPath is null) {
            return null;
        }

        var logger = Log.ForContext<ToastPresenter>();
        try {
            var own = Path.Combine(folders.Local, OwnShortcutName);
            // One left by a Stilion that ended meanwhile, maybe half written.
            File.Delete(own);
            try {
                if (NotificationMessage.MswUseToasts(own, App.AppUserModelId)) {
                    return new ToastPresenter();
                }
            } finally {
                File.Delete(own);
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Windows can't show notifications: the shortcut for wxWidgets can't be made or deleted");
            return null;
        }

        logger.Warning("Windows can't show notifications, though the shortcut {Path} is there", shortcutPath);
        return null;
    }

    /// <inheritdoc/>
    public bool Show(string message, NotificationSeverity severity, Action activated) {
        ArgumentException.ThrowIfNullOrEmpty(message);
        ArgumentNullException.ThrowIfNull(activated);

        NotificationMessage toast = new(App.Name, message, icon: severity switch {
            NotificationSeverity.Warning => MessageIcon.Warning,
            NotificationSeverity.Error => MessageIcon.Error,
            _ => MessageIcon.Information,
        });
        toast.Click += (_, _) => Application.TryPost(activated);
        if (!toast.Show()) {
            logger.Warning("Windows couldn't show a notification");
            toast.Dispose();
            return false;
        }

        shown.Enqueue(toast);
        if (shown.Count > KeptCount) {
            shown.Dequeue().Dispose();
        }

        return true;
    }

    /// <summary>Frees the notifications kept, before the event loop ends.</summary>
    public void Dispose() {
        while (shown.TryDequeue(out var toast)) {
            toast.Dispose();
        }
    }
}
