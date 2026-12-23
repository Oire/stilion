namespace Oire.Stilion.Coloring;

/// <summary>A language imported from a VS Code extension, as <see cref="ImportedGrammars"/> reads it back.</summary>
/// <param name="Id">The language's id, such as <c>elixir</c>.</param>
/// <param name="Name">Its first alias, such as <c>Elixir</c>, or null when the extension gives none.</param>
/// <param name="Scope">The TextMate scope of its grammar, such as <c>source.elixir</c>.</param>
/// <param name="Folder">The folder of the extension it was imported from.</param>
/// <param name="Extensions">The extensions of its files, each with its dot, such as <c>.ex</c>.</param>
/// <param name="FileNames">The names of files in it whatever their extension, such as <c>mix.lock</c>.</param>
internal sealed record ImportedLanguage(
    string Id,
    string? Name,
    string Scope,
    string Folder,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<string> FileNames
);
