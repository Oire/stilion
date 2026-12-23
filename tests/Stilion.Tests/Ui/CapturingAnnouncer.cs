using Oire.Stilion.Ui;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// An <see cref="IAnnouncer"/> that records every message and its priority, and says nothing: how tests
/// check what the app announces without a screen reader speaking.
/// </summary>
internal sealed class CapturingAnnouncer: IAnnouncer {
    private readonly List<(string Message, AnnouncementPriority Priority)> announced = [];

    /// <summary>Every announcement so far, oldest first.</summary>
    public IReadOnlyList<(string Message, AnnouncementPriority Priority)> Announced => announced;

    /// <summary>The messages so far, oldest first.</summary>
    public IReadOnlyList<string> Messages => [.. announced.Select(announcement => announcement.Message)];

    public void Announce(string message, AnnouncementPriority priority) {
        ArgumentNullException.ThrowIfNull(message);

        announced.Add((message, priority));
    }

    /// <summary>Forgets the announcements so far.</summary>
    public void Clear() => announced.Clear();
}
