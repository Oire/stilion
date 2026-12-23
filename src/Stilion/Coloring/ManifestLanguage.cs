namespace Oire.Stilion.Coloring;

/// <summary>
/// A language a VS Code extension's <c>package.json</c> contributes (<c>contributes.languages</c>),
/// every entry of the same id merged into one, as VS Code merges them.
/// </summary>
/// <param name="Id">The language's id, such as <c>elixir</c>.</param>
/// <param name="Name">Its first alias, such as <c>Elixir</c>, or null when it has none.</param>
/// <param name="Extensions">The extensions of its files, each with its dot, such as <c>.ex</c>.</param>
/// <param name="FileNames">The names of files in it whatever their extension, such as <c>mix.lock</c>.</param>
internal sealed record ManifestLanguage(
    string Id,
    string? Name,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<string> FileNames
);
