using Oire.Stilion.Ui;

namespace Oire.Stilion.Notifications;

/// <summary>A main window, as the <see cref="NotificationCenter"/> needs it.</summary>
internal interface INotificationWindow {
    /// <summary>What the window announces through.</summary>
    IAnnouncer Announcer { get; }

    /// <summary>
    /// Whether the list of notifications has the focus and is on <paramref name="notification"/>: asked as it's
    /// posted, it means that the list just moved to it, which the screen reader reads by itself.
    /// </summary>
    bool IsReading(Notification notification);

    /// <summary>
    /// Brings the window forward on its Notifications page, with <paramref name="notification"/> selected,
    /// or the newest one when it has gone since: the user activated its Windows notification.
    /// </summary>
    void ShowNotification(Notification notification);
}
