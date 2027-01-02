namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>What a page of Settings has to say of the changes it made beside the settings (<see cref="SettingsPanel.ApplyChanges"/>).</summary>
/// <param name="LeftOut">What was left out and why, in short sentences; null when everything was done.</param>
/// <param name="Note">What the user should know of what was done; null when there's nothing.</param>
internal sealed record AppliedChanges(string? LeftOut, string? Note) {
    /// <summary>Everything was done, or there was nothing to do, and nothing needs saying.</summary>
    public static readonly AppliedChanges None = new(null, null);
}
