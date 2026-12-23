using Serilog;
using WxKit;

namespace Oire.Stilion.Notifications;

/// <summary>
/// The app's notifications, one center for every window: what the user may act on later, listed on each
/// window's Notifications page (<see cref="Ui.Panes.NotificationsPane"/>) until it's dismissed. They aren't kept
/// in the session.
/// </summary>
/// <remarks>
/// <para>
/// Posting one tells the user once. While Stilion is the application in use, its sentence is announced; while
/// another is, a Windows notification says it instead, never both, since screen readers read those themselves.
/// It's announced all the same when the user turned Windows notifications off, or Windows can't show it, and
/// not when the screen reader reads it in the list (<see cref="INotificationWindow.IsReading"/>).
/// Posting never shows the page, nor moves the focus or the selection.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class NotificationCenter {
    private readonly IToastPresenter? toasts;
    private readonly Func<bool> wantsToasts;
    private readonly ILogger logger = Log.ForContext<NotificationCenter>();

    /// <summary>The notifications, newest first.</summary>
    private readonly List<Notification> notifications = [];

    /// <summary>The open windows, the one active last at the end.</summary>
    private readonly List<INotificationWindow> windows = [];

    /// <summary>A center with no notification and no window.</summary>
    /// <param name="toasts">What shows Windows notifications; null where none can be shown, as in tests.</param>
    /// <param name="wantsToasts">Whether the user wants Windows notifications, as the settings say now; null for yes.</param>
    public NotificationCenter(IToastPresenter? toasts = null, Func<bool>? wantsToasts = null) {
        this.toasts = toasts;
        this.wantsToasts = wantsToasts ?? (static () => true);
    }

    /// <summary>Raised after the notifications changed, before a new one is told.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Whether the user is in one of Stilion's windows, dialogs included; tests replace it, since theirs never
    /// have the foreground.
    /// </summary>
    internal Func<bool> IsAppActive { get; set; } = NativeMethods.IsForegroundOurs;

    /// <summary>The window active last, or still active; null with no window.</summary>
    internal INotificationWindow? ActiveWindow => windows.LastOrDefault();

    /// <summary>Whether <paramref name="notification"/> is listed still.</summary>
    public bool Contains(Notification notification) => notifications.Contains(notification);

    /// <summary>The notifications <paramref name="window"/> lists, newest first: its own, and those of every window.</summary>
    public IReadOnlyList<Notification> For(INotificationWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        return [.. notifications.Where(notification => IsListedIn(notification, window))];
    }

    /// <summary>
    /// Adds <paramref name="notification"/>, in place of the earlier one with its key, and tells the user once;
    /// does nothing when the window it concerns has closed.
    /// </summary>
    public void Post(Notification notification) {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.Window is { } own && !windows.Contains(own)) {
            logger.Information("Not posting a notification, its window closed: {Message}", notification.Message);
            return;
        }

        notifications.RemoveAll(notification.Replaces);
        notifications.Insert(0, notification);
        Changed?.Invoke(this, EventArgs.Empty);
        Tell(notification);
    }

    /// <summary>Takes <paramref name="notification"/> off the list, silently; nothing happens when it's gone already.</summary>
    public void Dismiss(Notification notification) {
        ArgumentNullException.ThrowIfNull(notification);

        if (notifications.Remove(notification)) {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Takes every notification <paramref name="window"/> lists off the list, silently.</summary>
    public void Clear(INotificationWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        if (notifications.RemoveAll(notification => IsListedIn(notification, window)) > 0) {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A window opened, which tells the user of the notifications until another is active.</summary>
    internal void Add(INotificationWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        windows.Add(window);
    }

    /// <summary><paramref name="window"/> was activated: what concerns no window is told through it from now on.</summary>
    internal void NoteActive(INotificationWindow window) {
        if (windows.Remove(window)) {
            windows.Add(window);
        }
    }

    /// <summary><paramref name="window"/> closed: its own notifications go with it.</summary>
    internal void Remove(INotificationWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        windows.Remove(window);
        if (notifications.RemoveAll(notification => ReferenceEquals(notification.Window, window)) > 0) {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool IsListedIn(Notification notification, INotificationWindow window) =>
        notification.Window is null || ReferenceEquals(notification.Window, window);

    /// <summary>
    /// Tells the user of <paramref name="notification"/> once: in a Windows notification while another
    /// application is in use, or else announced in the window active last.
    /// </summary>
    private void Tell(Notification notification) {
        // While Stilion is in use, the list may have moved to it, in place of the one selected or as the first.
        var isTold = IsAppActive()
            ? windows.Exists(window => window.IsReading(notification))
            : toasts is not null
                && wantsToasts()
                && toasts.Show(notification.Message, notification.Severity, () => Activate(notification));
        if (isTold) {
            return;
        }

        if (windows.Count == 0) {
            logger.Warning("No window to announce a notification in: {Message}", notification.Message);
            return;
        }

        windows[^1].Announcer.Announce(notification.Message, AnnouncementPriority.Medium);
    }

    /// <summary>
    /// The user activated the Windows notification of <paramref name="notification"/>: its window shows it, or the
    /// one active last when it has none, or that one closed.
    /// </summary>
    private void Activate(Notification notification) {
        var window = notification.Window is { } own && windows.Contains(own) ? own : ActiveWindow;
        window?.ShowNotification(notification);
    }
}
