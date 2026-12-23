namespace Oire.Stilion.Services.Configuration;

/// <summary>A section of <c>settings.json</c>, as <see cref="SettingsService.Changed"/> names it.</summary>
internal enum SettingsSection {
    /// <summary><see cref="AppSettings.General"/>.</summary>
    General,

    /// <summary><see cref="AppSettings.Editor"/>.</summary>
    Editor,

    /// <summary><see cref="AppSettings.Appearance"/>.</summary>
    Appearance,

    /// <summary><see cref="AppSettings.Files"/>.</summary>
    Files,

    /// <summary><see cref="AppSettings.Notifications"/>.</summary>
    Notifications,

    /// <summary><see cref="AppSettings.Updates"/>.</summary>
    Updates,

    /// <summary><see cref="AppSettings.Recent"/>.</summary>
    Recent,
}
