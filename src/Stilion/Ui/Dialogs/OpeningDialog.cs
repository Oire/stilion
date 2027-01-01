using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Shows how far the opening of a file that takes long has come, in a labeled bar, with Cancel, which has the focus and
/// which Escape presses. Whoever shows it closes it once the file is open (<see cref="Finish"/>).
/// </summary>
/// <remarks>
/// <para>
/// Its title names the file, which a screen reader reads as the dialog opens, so nothing else says it. Nor does Stilion say
/// how far the opening has come: a screen reader reads the bar by itself, as any program's in the window that has the focus,
/// and words of Stilion's own would talk over it. Before the first byte arrives nobody can know how far it is, and the bar
/// moves without a percentage. Once there was one, it stays while there's none, as for the moment a file is decoded: going
/// back to moving, the bar would tell of 0%.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class OpeningDialog: Dialog {
    /// <summary>The bar's smallest width, in device-independent pixels.</summary>
    private const int BarWidth = 320;

    /// <summary>Creates the dialog over <paramref name="parent"/>.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="percent">How far the opening has come, in percent; null when nobody can know.</param>
    public OpeningDialog(Window parent, string name, int? percent)
        // TRANSLATORS: The title of the window shown while a large file opens. {0} is its name.
        : base(parent, _("Opening {0}", name)) {
        ArgumentException.ThrowIfNullOrEmpty(name);

        // Just before the bar, which takes its name from it.
        // TRANSLATORS: The label of a progress bar: how far the opening of a file has come.
        ProgressLabel = new StaticText(this, _("Progress:"));
        Progress = new Gauge(this, 100) { MinSize = new Size(FromDip(BarWidth), -1) };
        var border = FromDip(10);
        var sides = Direction.Left | Direction.Right | Direction.Top;
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(ProgressLabel, new SizerFlags().Border(sides, border));
        sizer.Add(Progress, new SizerFlags().Expand().Border(sides, border));
        // Escape presses it.
        var buttons = CreateStdDialogButtonSizer(DialogButtons.Cancel);
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.All, border));
        Sizer = sizer;
        CancelButton = buttons.CancelButton ?? throw new InvalidOperationException("The dialog has no Cancel button.");
        // It opens where the opening is by now.
        if (percent is { } known) {
            Progress.Value = known;
        } else {
            IsIndeterminate = true;
            // Once: Windows moves it from then on.
            Progress.Pulse();
        }

        Fit();
        CenterOnParent();
        CancelButton.SetFocus();
    }

    /// <summary>The label of <see cref="Progress"/>.</summary>
    internal StaticText ProgressLabel { get; }

    /// <summary>How far the opening has come, in percent.</summary>
    internal Gauge Progress { get; }

    /// <summary>Cancel, which has the focus.</summary>
    internal Button CancelButton { get; }

    /// <summary>Whether the bar moves without a percentage, as it does until there's one.</summary>
    internal bool IsIndeterminate { get; private set; }

    /// <summary>Shows how far the opening has come; null, while nobody can know, leaves the bar as it is.</summary>
    internal void Report(int? percent) {
        if (percent is { } known && !IsDisposed && !IsBeingDeleted) {
            IsIndeterminate = false;
            Progress.Value = known;
        }
    }

    /// <summary>Closes the dialog: the opening ended.</summary>
    internal void Finish() {
        // Its window may be going, and it with it.
        if (IsDisposed || IsBeingDeleted) {
            return;
        }

        if (IsModal) {
            EndModal(StandardId.Ok);
        } else {
            Hide();
        }
    }
}
