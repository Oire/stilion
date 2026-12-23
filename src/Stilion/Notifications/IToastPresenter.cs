namespace Oire.Stilion.Notifications;

/// <summary>Shows Windows notifications (toasts); tests have one of their own, which shows nothing.</summary>
internal interface IToastPresenter {
    /// <summary>
    /// Shows <paramref name="message"/> in a Windows notification, which screen readers read themselves.
    /// </summary>
    /// <param name="message">The sentence it says.</param>
    /// <param name="severity">How serious it is, which its icon may show.</param>
    /// <param name="activated">Runs on the GUI thread when the user activates it.</param>
    /// <returns>Whether Windows took it: false means that the user hears nothing of it.</returns>
    bool Show(string message, NotificationSeverity severity, Action activated);
}
