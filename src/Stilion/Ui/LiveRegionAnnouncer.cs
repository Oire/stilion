using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// Announces through a window's <see cref="LiveRegion"/>, which raises a UI Automation notification: what
/// Narrator, and any other screen reader prism has no backend for, hears. <see cref="CompositeAnnouncer"/>
/// uses it only when <see cref="PrismAnnouncer"/> has no screen reader to speak through, so a screen reader
/// that reads both never hears a message twice.
/// </summary>
internal sealed class LiveRegionAnnouncer: IAnnouncer {
    private readonly LiveRegion region;

    /// <param name="region">The live region of the window the announcements are about.</param>
    public LiveRegionAnnouncer(LiveRegion region) =>
        this.region = region ?? throw new ArgumentNullException(nameof(region));

    /// <summary>
    /// Announces <paramref name="message"/> as a UI Automation notification.
    /// <see cref="AnnouncementPriority.High"/> cuts off what is being said.
    /// </summary>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    public void Announce(string message, AnnouncementPriority priority) {
        ArgumentNullException.ThrowIfNull(message);

        // False only means no UI Automation client, so no screen reader, is listening.
        _ = region.Announce(message, priority);
    }
}
