namespace Oire.Punctum.Services.Configuration;

/// <summary>What <see cref="SettingsService.Changed"/> says: the section that changed.</summary>
internal sealed class SettingsChangedEventArgs(SettingsSection section): EventArgs {
    /// <summary>The section whose values changed; the new values are in <see cref="SettingsService.Current"/>.</summary>
    public SettingsSection Section { get; } = section;
}
