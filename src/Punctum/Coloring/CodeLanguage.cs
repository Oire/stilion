namespace Oire.Punctum.Coloring;

/// <summary>A language <see cref="GrammarCatalog"/> colors, with the grammar it's colored with.</summary>
/// <param name="Id">The language's id, as VS Code knows it, such as <c>csharp</c> or <c>kotlin</c>.</param>
/// <param name="Name">
/// Its name, as VS Code shows it in its status bar: the language's first alias, such as <c>C#</c>.
/// </param>
/// <param name="Scope">
/// The TextMate scope of the grammar a file in it starts in, such as <c>source.cs</c>.
/// </param>
internal sealed record CodeLanguage(string Id, string Name, string Scope);
