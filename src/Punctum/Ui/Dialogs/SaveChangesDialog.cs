using WxKit;
using static WxKit.Gettext;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Ui.Dialogs;

/// <summary>
/// Asks whether to save a modified document before it closes: "Save changes to X?", with Save,
/// Don't Save and Cancel. Escape, and the title bar's close button, answer Cancel.
/// </summary>
/// <remarks>
/// It's wxWidgets' message dialog, which on Windows, with buttons of its own labels, is Windows'
/// task dialog, as Notepad asks: screen readers read its question as it opens.
/// </remarks>
internal static class SaveChangesDialog {
    /// <summary>The question, for the document <paramref name="name"/>.</summary>
    internal static string Question(string name) => _("Save changes to {0}?", name);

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
        dialog.SetYesNoCancelLabels(_("&Save"), _("Do&n't Save"), _("Cancel"));
        return ToAnswer(dialog.ShowModal());
    }

    /// <summary>The answer the button <paramref name="id"/> closed the dialog with gives.</summary>
    internal static SaveChangesAnswer ToAnswer(int id) => id switch {
        StandardId.Yes => SaveChangesAnswer.Save,
        StandardId.No => SaveChangesAnswer.DontSave,
        _ => SaveChangesAnswer.Cancel,
    };
}
