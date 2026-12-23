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

    private readonly ILogger logger = Log.ForContext<ToastPresenter>();
    private readonly Queue<NotificationMessage> shown = new();

    private ToastPresenter() { }

    /// <summary>
    /// Has Windows show toasts as <see cref="App.AppUserModelId"/>'s; call it once, at startup. Null, so
    /// notifications are announced instead, when there is no shortcut, or Windows can't show toasts.
    /// </summary>
    /// <param name="shortcutPath">
    /// The installer's shortcut (<see cref="ToastShortcut.Find()"/>), in full; null when there's none, and
    /// then wxWidgets is never asked, since it would make one.
    /// </param>
    public static ToastPresenter? Create(string? shortcutPath) {
        if (shortcutPath is null) {
            return null;
        }

        if (NotificationMessage.MswUseToasts(shortcutPath, App.AppUserModelId)) {
            return new ToastPresenter();
        }

        Log.ForContext<ToastPresenter>().Warning("Windows can't show notifications with the shortcut {Path}", shortcutPath);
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
