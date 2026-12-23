namespace Oire.Stilion.Coloring;

/// <summary>
/// A TextMate grammar a VS Code extension's <c>package.json</c> contributes (<c>contributes.grammars</c>).
/// </summary>
/// <param name="ScopeName">The grammar's scope, such as <c>source.elixir</c>.</param>
/// <param name="Path">Its file's path in the extension, such as <c>./syntaxes/elixir.json</c>.</param>
/// <param name="Language">
/// The id of the language it colors, or null for a grammar other grammars include or inject into.
/// </param>
/// <param name="InjectTo">The scopes of the grammars it injects itself into, such as <c>source.js</c>.</param>
/// <param name="EmbeddedLanguages">
/// The languages of the scopes it embeds, by scope, such as <c>meta.embedded.block.html</c> to
/// <c>html</c>. They give tokens a language, not a color, so coloring never reads them.
/// </param>
internal sealed record ManifestGrammar(
    string ScopeName,
    string Path,
    string? Language,
    IReadOnlyList<string> InjectTo,
    IReadOnlyDictionary<string, string> EmbeddedLanguages
);
