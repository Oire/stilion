namespace Oire.Stilion.Tests.Localization;

/// <summary>Finds what would show in English, or not at all, in a language whose catalog looks translated.</summary>
internal static class CatalogChecker {
    /// <summary>
    /// What's wrong with <paramref name="catalog"/>, made from <paramref name="template"/>: a string it lacks,
    /// a fuzzy or an empty entry, a plural without a form for each the language has, and a header that
    /// doesn't say how many. Empty when nothing is.
    /// </summary>
    public static IReadOnlyList<string> FindProblems(PoCatalog template, PoCatalog catalog) {
        List<string> problems = [];
        if (catalog.PluralFormCount is null) {
            problems.Add("no Plural-Forms");
        }

        var translated = catalog.Entries.Select(static entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        problems.AddRange(template.Entries
            .Where(entry => !translated.Contains(entry.Key))
            .Select(static entry => $"missing: {entry.Text}"));
        foreach (var entry in catalog.Entries) {
            if (entry.IsFuzzy) {
                problems.Add($"fuzzy: {entry.Text}");
            } else if (!entry.IsTranslated) {
                problems.Add($"empty: {entry.Text}");
            } else if (entry.Plural is not null && entry.Translations.Count != catalog.PluralFormCount) {
                problems.Add($"plural forms: {entry.Text}");
            }
        }

        return problems;
    }
}
