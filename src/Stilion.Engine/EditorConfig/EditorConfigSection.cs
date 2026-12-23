namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>
/// One section of an <c>.editorconfig</c> file: the glob in its header, and its pairs in the order
/// the file has them, keys lowercased and values as written.
/// </summary>
/// <param name="Glob">Which files the section is for.</param>
/// <param name="Pairs">The section's pairs; a later pair with the same key wins.</param>
public sealed record EditorConfigSection(EditorConfigGlob Glob, IReadOnlyList<KeyValuePair<string, string>> Pairs);
