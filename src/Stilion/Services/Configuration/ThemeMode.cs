namespace Oire.Stilion.Services.Configuration;

/// <summary>How the editor's theme is chosen.</summary>
internal enum ThemeMode {
    /// <summary>
    /// The light or the dark theme as Windows is light or dark, and the system's colors in high
    /// contrast; the default.
    /// </summary>
    FollowWindows,

    /// <summary>The fixed theme, whatever Windows shows.</summary>
    Fixed,
}
