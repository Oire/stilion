using TextMateSharp.Grammars;

namespace Oire.Punctum.Coloring;

/// <summary>
/// A color theme the <see cref="ThemeCatalog"/> lists: one bundled with TextMateSharp, or one the
/// user imported, which is a file in the themes folder.
/// </summary>
/// <param name="Name">
/// The name the settings keep, such as <c>Light+</c>; never translated, so a theme chosen stays
/// chosen in any language.
/// </param>
/// <param name="DisplayName">The name the theme menu shows, translated where it says what the theme is.</param>
/// <param name="Bundled">The bundled theme, or null for an imported one.</param>
/// <param name="FilePath">The imported theme's file, or null for a bundled one.</param>
internal sealed record ColorTheme(string Name, string DisplayName, ThemeName? Bundled, string? FilePath) {
    /// <summary>Whether the user imported the theme.</summary>
    public bool IsImported => FilePath is not null;
}
