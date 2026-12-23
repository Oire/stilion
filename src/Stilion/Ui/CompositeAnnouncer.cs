using Oire.Stilion.Utils;
using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// The app's announcer: tries the screen reader through prism first, and only when prism has none to
/// speak through, hands the message to the fallback, the window's <see cref="LiveRegionAnnouncer"/>.
/// </summary>
/// <remarks>
/// prism's best backend is a speech engine when only Narrator runs, since prism reaches Narrator only
/// through its UI Automation backend, which it never picks by itself; the live region's UI Automation
/// notification is what Narrator hears. Never both: NVDA, and JAWS too, also read UI Automation
/// notifications, and would say the message twice.
/// </remarks>
internal sealed class CompositeAnnouncer: IAnnouncer {
    private readonly PrismAnnouncer primary;
    private readonly IAnnouncer fallback;

    /// <param name="primary">The announcer through prism, tried first.</param>
    /// <param name="fallback">What announces when <paramref name="primary"/> has no screen reader.</param>
    public CompositeAnnouncer(PrismAnnouncer primary, IAnnouncer fallback) {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(fallback);

        this.primary = primary;
        this.fallback = fallback;
    }

    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    public void Announce(string message, AnnouncementPriority priority) {
        // The marks are for the eye alone.
        var spoken = RightToLeftText.Remove(message);
        if (!primary.TryAnnounce(spoken, priority)) {
            fallback.Announce(spoken, priority);
        }
    }
}
