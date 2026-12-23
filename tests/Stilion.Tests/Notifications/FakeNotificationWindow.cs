using Oire.Stilion.Notifications;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;

namespace Oire.Stilion.Tests.Notifications;

/// <summary>A window for the <see cref="NotificationCenter"/>, with no window behind it, that keeps what it's told.</summary>
internal sealed class FakeNotificationWindow: INotificationWindow {
    /// <summary>What was announced in it.</summary>
    public CapturingAnnouncer Announcer { get; } = new();

    /// <summary>The notifications it was asked to show, oldest first.</summary>
    public List<Notification> Shown { get; } = [];

    /// <summary>The notification the screen reader reads in its list as it's posted; null for none.</summary>
    public Notification? Read { get; set; }

    /// <inheritdoc/>
    public bool IsReading(Notification notification) => ReferenceEquals(Read, notification);

    IAnnouncer INotificationWindow.Announcer => Announcer;

    /// <inheritdoc/>
    public void ShowNotification(Notification notification) => Shown.Add(notification);
}
