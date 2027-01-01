using Oire.Stilion.Ui.Dialogs;
using WxKit;

namespace Oire.Stilion.Documents;

/// <summary>
/// The files a window is opening, each a <see cref="FileOpening"/>, and the dialog one of them shows once it takes long:
/// one dialog at a time, the next file's once the one before is gone.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class FileOpenings {
    /// <summary>How long a file may take to open before the dialog shows.</summary>
    internal static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(1);

    /// <summary>Files open in <paramref name="parent"/>, which the dialog is shown over.</summary>
    /// <param name="parent">The window.</param>
    public FileOpenings(Window parent) {
        ArgumentNullException.ThrowIfNull(parent);

        Parent = parent;
    }

    /// <summary>
    /// The opening whose dialog is shown now; null while none is. Meanwhile the focus is in the dialog, which came by
    /// itself: the user hasn't left the editor for it, so nothing that follows from leaving it may happen.
    /// </summary>
    public FileOpening? Shown { get; internal set; }

    /// <summary>The window the files open in.</summary>
    internal Window Parent { get; }

    /// <summary>How long a file may take to open before the dialog shows; tests change it.</summary>
    internal TimeSpan Delay { get; set; } = DefaultDelay;

    /// <summary>Shows the dialog until it closes, and gives the button that closed it; tests replace it.</summary>
    internal Func<OpeningDialog, int> ShowDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// Gives the focus back to what had it before a dialog, once the user canceled there, or to the current editor when
    /// that is gone. The window sets it.
    /// </summary>
    internal Action<Window?> GiveFocusBack { get; set; } = static focused => focused?.SetFocus();

    /// <summary>
    /// Raised before the dialog is made, which takes the focus, each time one is to show. <see cref="DialogClosed"/> follows.
    /// </summary>
    public event EventHandler? DialogShowing;

    /// <summary>
    /// Raised once the dialog is gone, and what the file's opening went on with is done, such as a question: what had the
    /// focus before the dialog may have it again, or not.
    /// </summary>
    public event EventHandler? DialogClosed;

    /// <summary>Raises <see cref="DialogShowing"/>.</summary>
    internal void NoteShowing() => DialogShowing?.Invoke(this, EventArgs.Empty);

    /// <summary>Raises <see cref="DialogClosed"/>.</summary>
    internal void NoteClosed() => DialogClosed?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Begins opening the file named <paramref name="name"/>, whose dialog shows once it takes longer than
    /// <see cref="Delay"/>, unless <paramref name="isWanted"/> says no by then: the user went on to something else.
    /// </summary>
    public FileOpening Start(string name, Func<bool>? isWanted) {
        ArgumentException.ThrowIfNullOrEmpty(name);

        FileOpening opening = new(this, name, isWanted);
        opening.Resume();
        return opening;
    }
}
