using Oire.Stilion.Ui.Commands;

namespace Oire.Stilion.Notifications;

/// <summary>One thing the user can do about a <see cref="Notification"/>, a button under the list of them.</summary>
internal sealed record NotificationAction {
    /// <summary>An action whose button says <paramref name="label"/>.</summary>
    /// <param name="label">
    /// What the button says, translated, with an ampersand before its mnemonic, such as "&amp;Install"; not
    /// that of another action of the notification, nor of Dismiss or Clear All beside them.
    /// </param>
    /// <param name="run">What it does. Called on the GUI thread.</param>
    /// <param name="dismisses">Whether the notification goes, just before it runs.</param>
    /// <exception cref="ArgumentException">The label has no mnemonic.</exception>
    public NotificationAction(string label, Action run, bool dismisses = true) {
        ArgumentNullException.ThrowIfNull(run);
        if (!CommandCatalog.HasMnemonic(label)) {
            throw new ArgumentException($"The action \"{label}\" has no mnemonic: an ampersand before a letter.", nameof(label));
        }

        Label = label;
        Run = run;
        Dismisses = dismisses;
    }

    /// <summary>What its button says, with its mnemonic.</summary>
    public string Label { get; }

    /// <summary>What it does.</summary>
    public Action Run { get; }

    /// <summary>Whether the notification goes, just before it runs.</summary>
    public bool Dismisses { get; }
}
