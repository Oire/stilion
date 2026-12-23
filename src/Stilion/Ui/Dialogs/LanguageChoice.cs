using Oire.Stilion.Coloring;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>The language chosen in <see cref="LanguageDialog"/>.</summary>
/// <param name="Language">The language, or null for plain text, which nothing colors.</param>
internal sealed record LanguageChoice(CodeLanguage? Language);
