using Oire.Stilion.Ui;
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
    /// <param name="announcer">Says how far an opening has come.</param>
    public FileOpenings(Window parent, IAnnouncer announcer) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(announcer);

        Parent = parent;
        Announcer = announcer;
    }

    /// <summary>
    /// The opening whose dialog is shown now; null while none is. Meanwhile the focus is in the dialog, which came by
    /// itself: the user hasn't left the editor for it, so nothing that follows from leaving it may happen.
    /// </summary>
    public FileOpening? Shown { get; internal set; }

    /// <summary>The window the files open in.</summary>
    internal Window Parent { get; }

    /// <summary>Says how far an opening has come.</summary>
    internal IAnnouncer Announcer { get; }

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
    /// Raised once the dialog is gone, and what the file's opening went on with is done, with what had the focus before the
    /// dialog, null for nothing: it may have it again, or not.
    /// </summary>
    public event EventHandler<Window?>? DialogClosed;

    /// <summary>Raises <see cref="DialogClosed"/>.</summary>
    internal void NoteClosed(Window? focused) => DialogClosed?.Invoke(this, focused);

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
