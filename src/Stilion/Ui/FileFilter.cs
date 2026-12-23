using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// The kinds of file a file dialog offers, as wxWidgets takes them, such as
/// <c>All files (*.*)|*.*</c>: only the words come from a catalog, so no translation can break the patterns.
/// </summary>
internal static class FileFilter {
    /// <summary>Every file, which each dialog offers last.</summary>
    // TRANSLATORS: A kind of file, in the dialogs that open, save or choose a file.
    public static string AllFiles => For(_("All files"), "*.*");

    /// <summary>The files that match any of <paramref name="patterns"/>, such as <c>*.json</c>, called <paramref name="name"/>.</summary>
    public static string For(string name, params ReadOnlySpan<string> patterns) {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (patterns.IsEmpty) {
            throw new ArgumentException("A kind of file has a pattern.", nameof(patterns));
        }

        return $"{name} ({String.Join(", ", patterns)})|{String.Join(';', patterns)}";
    }

    /// <summary>Several kinds, the first the one the dialog starts with.</summary>
    public static string Join(params ReadOnlySpan<string> kinds) => String.Join('|', kinds);
}
