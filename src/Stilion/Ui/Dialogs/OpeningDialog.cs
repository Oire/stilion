using System.Globalization;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Shows how far the opening of a file that takes long has come, in a labeled bar, with Cancel, which has the focus and
/// which Escape presses. Whoever shows it closes it once the file is open (<see cref="Finish"/>).
/// </summary>
/// <remarks>
/// <para>
/// Its title names the file, which a screen reader reads as the dialog opens, so nothing else says it. By itself it then
/// says each quarter, as <see cref="UpdateDialog"/> does. While nobody can know how far the opening has come, as before the
/// first byte arrives, the bar moves without a percentage, and nothing is said.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class OpeningDialog: Dialog {
    /// <summary>How far apart the percentages said by themselves are.</summary>
    internal const int AnnouncedStep = 25;

    /// <summary>The bar's smallest width, in device-independent pixels.</summary>
    private const int BarWidth = 320;

    /// <summary>How often the bar moves while it has no percentage.</summary>
    private static readonly TimeSpan PulseInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>How many times the bar stays as it is before it goes from a percentage to none, which may last a moment only.</summary>
    private const int PulsesHeld = 5;

    private readonly IAnnouncer announcer;
    private readonly Timer pulse = new();
    private int pulsesToHold;
    private int announced;

    /// <summary>Creates the dialog over <paramref name="parent"/>.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="percent">How far the opening has come, in percent; null when nobody can know.</param>
    /// <param name="announcer">Says each quarter.</param>
    public OpeningDialog(Window parent, string name, int? percent, IAnnouncer announcer)
        // TRANSLATORS: The title of the window shown while a large file opens. {0} is its name.
        : base(parent, _("Opening {0}", name)) {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(announcer);

        this.announcer = announcer;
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
        pulse.Tick += (_, _) => Pulse();
        Disposed += (_, _) => pulse.Dispose();
        // It opens where the opening is by now, with nothing to say of it.
        announced = percent ?? 0;
        Show(percent, isAtOnce: true);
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

    /// <summary>Whether the bar moves without a percentage, or is about to.</summary>
    internal bool IsIndeterminate => pulse.IsRunning;

    /// <summary>Shows how far the opening has come, and says it at each quarter; null while nobody can know.</summary>
    internal void Report(int? percent) {
        if (IsDisposed || IsBeingDeleted) {
            return;
        }

        Show(percent, isAtOnce: false);
        if (percent is not { } known) {
            return;
        }

        if (known < 100 && known / AnnouncedStep > announced / AnnouncedStep) {
            announcer.Announce(
                // TRANSLATORS: Said while a file opens. {0} is how much of it is open, a percentage such as 50%.
                _("{0} done.", (known / 100.0).ToString("P0", CultureInfo.CurrentCulture)),
                AnnouncementPriority.Medium
            );
        }

        announced = Math.Max(announced, known);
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

    private void Show(int? percent, bool isAtOnce) {
        if (percent is { } known) {
            if (pulse.IsRunning) {
                pulse.Stop();
                // Moving without a percentage, the bar forgets where it was, and setting it there again would do nothing.
                Progress.Value = known == 0 ? 1 : 0;
            }

            Progress.Value = known;
        } else if (!pulse.IsRunning) {
            pulsesToHold = isAtOnce ? 0 : PulsesHeld;
            pulse.Start(PulseInterval, oneShot: false);
            if (isAtOnce) {
                Pulse();
            }
        }
    }

    private void Pulse() {
        if (pulsesToHold > 0) {
            pulsesToHold--;
        } else {
            Progress.Pulse();
        }
    }
}
