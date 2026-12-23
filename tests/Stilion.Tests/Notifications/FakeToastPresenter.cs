using Oire.Stilion.Notifications;

namespace Oire.Stilion.Tests.Notifications;

/// <summary>
/// An <see cref="IToastPresenter"/> that shows nothing and keeps what it was given: a test never shows a real
/// Windows notification, for which wxWidgets would leave a shortcut to the test program in the Start menu.
/// </summary>
internal sealed class FakeToastPresenter: IToastPresenter {
    private readonly List<(string Message, NotificationSeverity Severity, Action Activated)> shown = [];

    /// <summary>Whether Windows takes the notifications.</summary>
    public bool Works { get; set; } = true;

    /// <summary>The sentences shown so far, oldest first.</summary>
    public IReadOnlyList<string> Messages => [.. shown.Select(toast => toast.Message)];

    /// <summary>How serious the last one was.</summary>
    public NotificationSeverity LastSeverity => shown[^1].Severity;

    /// <inheritdoc/>
    public bool Show(string message, NotificationSeverity severity, Action activated) {
        if (Works) {
            shown.Add((message, severity, activated));
        }

        return Works;
    }

    /// <summary>Activates the notification at <paramref name="index"/>, as the user does.</summary>
    public void Activate(int index) => shown[index].Activated();
}
