using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// The text wxWidgets writes itself in what Stilion shows, marked here so that Stilion's catalogs hold it too:
/// wxWidgets has no catalog for Hebrew, and looks its own text up in every catalog loaded, Stilion's
/// first, so these translations are used in every language.
/// </summary>
/// <remarks>
/// What Windows writes, such as the file dialogs' buttons, is in Windows' language. A stock button or a message
/// box of another kind adds its text here (<c>StockLabelTests</c>). Cancel is on Stilion's own questions
/// too, but has its place here all the same.
/// </remarks>
internal static class StockLabels {
    /// <summary>Each text in the language in force, by what wxWidgets calls it.</summary>
    public static IReadOnlyDictionary<string, string> All => new Dictionary<string, string> {
        // TRANSLATORS: The button of dialogs and messages. It has no letter to underline, as in Windows.
        ["OK"] = _("OK"),
        // TRANSLATORS: The button of dialogs and questions. It has no letter to underline, as in Windows.
        ["Cancel"] = _("Cancel"),
        // TRANSLATORS: The button of Settings that puts the changes into effect and leaves the dialog open.
        ["&Apply"] = _("&Apply"),
        // TRANSLATORS: The title of the About box. %s is Stilion: keep it, wherever the name goes.
        ["About %s"] = _("About %s"),
    };
}
