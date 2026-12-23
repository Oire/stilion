using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui.Dialogs;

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
        dialog.OkLabel = question.Buttons.Yes;
        dialog.CancelLabel = question.Buttons.No;
        return dialog.ShowModal() == StandardId.Ok;
    }

    /// <summary>
    /// Asks <paramref name="question"/> over <paramref name="parent"/> with its check box under it,
    /// unchecked, such as "Don't ask again" (<see cref="QuestionButtons.CheckBox"/>), and says
    /// whether the answer was yes and whether the box was checked. Must be called on the GUI thread.
    /// </summary>
    /// <remarks>
    /// wxWidgets' rich message dialog, which on Windows is the task dialog with its verification
    /// check box: Escape, and the title bar's close button, still answer no.
    /// </remarks>
    public static (bool IsYes, bool IsChecked) AskWithCheckBox(Window parent, Question question) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(question);
        ArgumentException.ThrowIfNullOrEmpty(question.Buttons.CheckBox);

        var style = MessageDialogStyle.Ok | MessageDialogStyle.Cancel | MessageDialogStyle.IconWarning;
        if (question.IsNoDefault) {
            style |= MessageDialogStyle.CancelDefault;
        }

        using RichMessageDialog dialog = new(parent, question.Text, App.Name, style);
        dialog.OkLabel = question.Buttons.Yes;
        dialog.CancelLabel = question.Buttons.No;
        dialog.ShowCheckBox(question.Buttons.CheckBox, false);
        var isYes = dialog.ShowModal() == StandardId.Ok;
        return (isYes, dialog.IsCheckBoxChecked);
    }
}
