namespace Oire.Stilion.Notifications;

/// <summary>How serious a <see cref="Notification"/> is; its sentence says so by itself, whatever shows it.</summary>
internal enum NotificationSeverity {
    /// <summary>Something the user may want to know or do, such as an update to install.</summary>
    Information,

    /// <summary>Something that works less well than it could, such as a tool that isn't there.</summary>
    Warning,

    /// <summary>Something that failed, such as a file that couldn't save itself.</summary>
    Error,
}
