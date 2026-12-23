namespace Oire.Stilion.Coloring;

/// <summary>
/// A language Stilion bundles, from <c>TextMateSharp.Grammars</c> or one whose grammar Stilion
/// carries itself (<see cref="ExtraGrammars"/>), as its VS Code extension's <c>package.json</c>
/// declares it.
/// </summary>
/// <param name="Id">The language's id, such as <c>kotlin</c>.</param>
/// <param name="Name">Its name, its first alias in the extension, such as <c>Kotlin</c>.</param>
/// <param name="Scope">The TextMate scope of its grammar, such as <c>source.kotlin</c>.</param>
/// <param name="Extensions">The extensions of its files, each with its dot, such as <c>.kt</c>.</param>
/// <param name="FileNames">The names of files in it whatever their extension, such as <c>Cargo.lock</c>.</param>
internal sealed record BundledLanguage(
    string Id,
    string Name,
    string Scope,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<string> FileNames
);
