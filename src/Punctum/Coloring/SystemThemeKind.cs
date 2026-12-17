namespace Oire.Punctum.Coloring;

/// <summary>What Windows shows: light, dark, or high contrast.</summary>
internal enum SystemThemeKind {
    /// <summary>Applications are light.</summary>
    Light,

    /// <summary>Applications are dark, as the user asked in Windows' colors settings.</summary>
    Dark,

    /// <summary>A high contrast theme is on, whatever applications' light or dark setting says.</summary>
    HighContrast,
}
