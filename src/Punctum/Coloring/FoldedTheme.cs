using System.Text.Json;

namespace Oire.Punctum.Coloring;

/// <summary>
/// A VS Code color theme with everything it includes folded in, as <see cref="ThemeImporter"/> reads
/// it: its own name, its colors, and its token rules, the included theme's first.
/// </summary>
internal sealed class FoldedTheme {
    /// <summary>The name the theme file gives itself, or null when it gives none.</summary>
    public string? Name { get; init; }

    /// <summary>The <c>colors</c>, such as <c>editor.background</c>, each the last one given.</summary>
    public Dictionary<string, string> Colors { get; } = new(StringComparer.Ordinal);

    /// <summary>The token rules, in order: a later one wins over an earlier one for the same scope.</summary>
    public List<JsonElement> Rules { get; } = [];
}
