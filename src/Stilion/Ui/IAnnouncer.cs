using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// Has screen readers speak a message: feedback on the user's own action that no control of its own
/// shows, such as the file Ctrl+Tab switched to or what an undo put back. What tests fake.
/// </summary>
internal interface IAnnouncer {
    /// <summary>
    /// Announces <paramref name="message"/>, a short sentence in plain language. Pass
    /// <see cref="AnnouncementPriority.Medium"/> unless it has to cut off what's being said. Must be
    /// called on the GUI thread.
    /// </summary>
    void Announce(string message, AnnouncementPriority priority);
}
