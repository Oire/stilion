namespace Oire.Stilion.Coloring;

/// <summary>A language <see cref="GrammarCatalog"/> colors, with the grammar it's colored with.</summary>
/// <param name="Id">The language's id, as VS Code knows it, such as <c>csharp</c> or <c>kotlin</c>.</param>
/// <param name="Name">
/// Its name, as VS Code shows it in its status bar: the language's first alias, such as <c>C#</c>.
/// </param>
/// <param name="Scope">
/// The TextMate scope of the grammar a file in it starts in, such as <c>source.cs</c>.
/// </param>
/// <param name="ImportFolder">
/// The folder of the VS Code extension it was imported from (<see cref="GrammarImporter"/>), or
/// null for a language Stilion bundles.
/// </param>
internal sealed record CodeLanguage(string Id, string Name, string Scope, string? ImportFolder = null) {
    /// <summary>Whether the user imported it from a VS Code extension, rather than Stilion bundling it.</summary>
    public bool IsImported => ImportFolder is not null;
}
