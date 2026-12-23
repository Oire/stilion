namespace Oire.Stilion.Tests.Localization;

/// <summary>One string of a <see cref="PoCatalog"/>.</summary>
/// <param name="Context">What tells it from the same English elsewhere (<c>msgctxt</c>), or null.</param>
/// <param name="Text">The English (<c>msgid</c>); empty for the catalog's header.</param>
/// <param name="Plural">The English plural (<c>msgid_plural</c>), or null.</param>
/// <param name="Translations">The translation, or one for each plural form; empty where there's none.</param>
/// <param name="IsFuzzy">Whether it's marked for review, which keeps msgfmt from compiling it.</param>
internal sealed record PoEntry(
    string? Context,
    string Text,
    string? Plural,
    IReadOnlyList<string> Translations,
    bool IsFuzzy
) {
    /// <summary>What the entry is looked up by: its context and its English.</summary>
    public string Key => Context is null ? Text : $"{Context}\u0004{Text}";

    /// <summary>Whether every form has a translation.</summary>
    public bool IsTranslated => Translations.Count > 0 && Translations.All(static text => text.Length > 0);
}
