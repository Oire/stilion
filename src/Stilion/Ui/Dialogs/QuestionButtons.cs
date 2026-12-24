using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// The labels of a question's buttons, in the interface language. Every question Stilion asks takes one of these,
/// which nothing else can make, so the check that no two of them share a letter goes over them all.
/// </summary>
internal sealed record QuestionButtons {
    private QuestionButtons(string yes, string no, string? cancel = null, string? checkBox = null) {
        Yes = yes;
        No = no;
        Cancel = cancel;
        CheckBox = checkBox;
    }

    /// <summary>A file changed on disk: reads it again, or keeps what was changed here.</summary>
    public static QuestionButtons Reload => new(
        // TRANSLATORS: Button: reads the file from the disk again.
        _("&Reload"),
        _("&Keep My Changes")
    );

    /// <summary>A binary file: opens it anyway, or not.</summary>
    public static QuestionButtons Open => new(_("&Open"), _("Do&n't Open"));

    /// <summary>A file so large that opening it takes long: opens it, or not.</summary>
    public static QuestionButtons OpenLarge => new(_("&Open"), _("Cancel"));

    /// <summary>A modified file to read again in another encoding.</summary>
    public static QuestionButtons Reopen => new(_("&Reopen"), _("Do&n't Reopen"));

    /// <summary>A save that would lose something.</summary>
    public static QuestionButtons Save => new(_("&Save"), _("Do&n't Save"));

    /// <summary>A file that can't be saved where it is.</summary>
    public static QuestionButtons SaveElsewhere => new(_("Save &As..."), _("Cancel"));

    /// <summary>A modified document before it closes.</summary>
    public static QuestionButtons SaveChanges => new(_("&Save"), _("Do&n't Save"), _("Cancel"));

    /// <summary>A window's modified documents before it closes.</summary>
    public static QuestionButtons SaveAllChanges => new(_("Save &All"), _("Do&n't Save"), _("Cancel"));

    /// <summary>An imported language to remove.</summary>
    public static QuestionButtons Remove => new(
        _("&Remove"),
        // TRANSLATORS: Button: the answer no to Remove.
        _("&Keep")
    );

    /// <summary>A file or a folder to move to the Recycle Bin.</summary>
    public static QuestionButtons Delete => new(_("&Yes"), _("&No"), checkBox: _("&Don't ask again"));

    /// <summary>The button that answers yes, with its mnemonic.</summary>
    public string Yes { get; }

    /// <summary>The button that answers no; Escape presses it when there is no <see cref="Cancel"/>.</summary>
    public string No { get; }

    /// <summary>The button that gives no answer, which Escape presses; null when there is none.</summary>
    public string? Cancel { get; }

    /// <summary>The check box under the question; null when there is none.</summary>
    public string? CheckBox { get; }

    /// <summary>Every label, in order.</summary>
    public IReadOnlyList<string> Labels => [.. ((string?[])[Yes, No, Cancel, CheckBox]).OfType<string>()];
}
