using Oire.Stilion.Utils;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Asks whether to save a modified document before it closes: "Save changes to X?", with Save,
/// Don't Save and Cancel; or, before a window closes whose session isn't kept, whether to save all
/// its modified documents, with Save All, Don't Save and Cancel. Escape, and the title bar's close
/// button, answer Cancel.
/// </summary>
/// <remarks>
/// It's wxWidgets' message dialog, which on Windows, with buttons of its own labels, is Windows'
/// task dialog, as Notepad asks: screen readers read its question as it opens.
/// </remarks>
internal static class SaveChangesDialog {
    /// <summary>The question, for the document <paramref name="name"/>.</summary>
    internal static string Question(string name) =>
        // TRANSLATORS: {0} is a file's name. The buttons are Save, Don't Save and Cancel.
        _("Save changes to {0}?", name);

    /// <summary>
    /// Asks whether to save the changes to the document <paramref name="name"/>, over
    /// <paramref name="parent"/>, and waits for the answer. Must be called on the GUI thread.
    /// </summary>
    public static SaveChangesAnswer Ask(Window parent, string name) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentException.ThrowIfNullOrEmpty(name);

        using MessageDialog dialog = new(
            parent,
            Question(name),
            App.Name,
            MessageDialogStyle.YesNo | MessageDialogStyle.Cancel | MessageDialogStyle.IconWarning
        );
        var buttons = QuestionButtons.SaveChanges;
        dialog.YesLabel = buttons.Yes;
        dialog.NoLabel = buttons.No;
        dialog.CancelLabel = buttons.Cancel!;
        return ToAnswer(dialog.ShowModal());
    }

    /// <summary>The question before a window closes, for its modified documents <paramref name="names"/>.</summary>
    internal static string WindowQuestion(IReadOnlyList<string> names) {
        ArgumentNullException.ThrowIfNull(names);

        // TRANSLATORS: {0} is a file's name, or several with commas between them. The buttons are Save All, Don't
        // Save and Cancel.
        return _("Save changes to {0} before closing the window?", RightToLeftText.Join(names));
    }

    /// <summary>
    /// Asks whether to save the changes to the modified documents <paramref name="names"/> before their
    /// window closes, over <paramref name="parent"/>, with Save All, Don't Save and Cancel, and waits
    /// for the answer: Save All is <see cref="SaveChangesAnswer.Save"/>. Escape answers Cancel. Must be
    /// called on the GUI thread.
    /// </summary>
    public static SaveChangesAnswer AskForWindow(Window parent, IReadOnlyList<string> names) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(names);

        using MessageDialog dialog = new(
            parent,
            WindowQuestion(names),
            App.Name,
            MessageDialogStyle.YesNo | MessageDialogStyle.Cancel | MessageDialogStyle.IconWarning
        );
        var buttons = QuestionButtons.SaveAllChanges;
        dialog.YesLabel = buttons.Yes;
        dialog.NoLabel = buttons.No;
        dialog.CancelLabel = buttons.Cancel!;
        return ToAnswer(dialog.ShowModal());
    }

    /// <summary>The answer the button <paramref name="id"/> closed the dialog with gives.</summary>
    internal static SaveChangesAnswer ToAnswer(int id) => id switch {
        StandardId.Yes => SaveChangesAnswer.Save,
        StandardId.No => SaveChangesAnswer.DontSave,
        _ => SaveChangesAnswer.Cancel,
    };
}
