namespace Oire.Stilion.Notifications;

/// <summary>
/// Something the user may act on later rather than at once, such as an update to install, listed on the
/// Notifications page until it's dismissed (<see cref="NotificationCenter"/>). A question that needs an
/// answer now is a dialog instead.
/// </summary>
/// <remarks>Compared by reference: two with the same sentence are two notifications.</remarks>
internal sealed class Notification {
    /// <summary>What it says, translated: one short sentence.</summary>
    public required string Message { get; init; }

    /// <summary>How serious it is.</summary>
    public NotificationSeverity Severity { get; init; } = NotificationSeverity.Information;

    /// <summary>When it was posted.</summary>
    public DateTimeOffset Time { get; init; } = DateTimeOffset.Now;

    /// <summary>What the user can do about it, the first one what Enter does in the list; empty for nothing.</summary>
    public IReadOnlyList<NotificationAction> Actions { get; init; } = [];

    /// <summary>
    /// What it's about, such as "connection:ubuntu", never shown: one posted with the key of an earlier one
    /// for the same window replaces it. Null for one that replaces nothing.
    /// </summary>
    public string? Key { get; init; }

    /// <summary>The window it concerns, which alone lists it and which it goes with; null for one every window lists.</summary>
    public INotificationWindow? Window { get; init; }

    /// <summary>Whether it takes the place of <paramref name="earlier"/>: same key, same window.</summary>
    public bool Replaces(Notification earlier) {
        ArgumentNullException.ThrowIfNull(earlier);

        return Key is not null
            && String.Equals(Key, earlier.Key, StringComparison.Ordinal)
            && ReferenceEquals(Window, earlier.Window);
    }
}
