using Oire.Punctum.Coloring;

namespace Oire.Punctum.Ui.Dialogs;

/// <summary>The language chosen in <see cref="LanguageDialog"/>.</summary>
/// <param name="Language">The language, or null for plain text, which nothing colors.</param>
internal sealed record LanguageChoice(CodeLanguage? Language);
