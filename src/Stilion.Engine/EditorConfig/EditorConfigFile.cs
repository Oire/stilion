namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>One <c>.editorconfig</c> file, parsed.</summary>
/// <param name="IsRoot">Whether its preamble says <c>root = true</c>: no folder above it is searched.</param>
/// <param name="Sections">Its sections, in the order the file has them.</param>
public sealed record EditorConfigFile(bool IsRoot, IReadOnlyList<EditorConfigSection> Sections) {
    /// <summary>A file with nothing in it, as an empty <c>.editorconfig</c> is.</summary>
    public static EditorConfigFile Empty { get; } = new(false, []);
}
