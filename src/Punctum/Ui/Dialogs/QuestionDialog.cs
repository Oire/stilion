using WxKit;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Ui.Dialogs;

/// <summary>
/// Asks a <see cref="Question"/> and waits for the answer. Escape, and the title bar's close button,
/// answer no.
/// </summary>
/// <remarks>
/// It's wxWidgets' message dialog with two buttons of its own labels, which on Windows is Windows'
/// task dialog, as Notepad asks: screen readers read its question as it opens. Its buttons are OK
/// and Cancel, relabeled, since a task dialog with Yes and No buttons doesn't close with Escape.
/// </remarks>
internal static class QuestionDialog {
    /// <summary>
    /// Asks <paramref name="question"/> over <paramref name="parent"/>, and says whether the answer
    /// was yes. Must be called on the GUI thread.
    /// </summary>
    public static bool Ask(Window parent, Question question) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(question);

        var style = MessageDialogStyle.Ok | MessageDialogStyle.Cancel | MessageDialogStyle.IconWarning;
        if (question.IsNoDefault) {
            style |= MessageDialogStyle.CancelDefault;
        }

        using MessageDialog dialog = new(parent, question.Text, App.Name, style);
        dialog.SetOkCancelLabels(question.YesLabel, question.NoLabel);
        return dialog.ShowModal() == StandardId.Ok;
    }
}
