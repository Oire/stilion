using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// The splitter of the editor tabs, on top, and the bottom pane under them, on the right of the side
/// bar (<see cref="SideBarSplitter"/>). The pane is hidden by unsplitting, never destroyed, and shown
/// again as tall as it was. Its sash moves with the mouse, and with the keyboard through
/// <see cref="Heighten"/> and <see cref="Shorten"/>, by a tenth of the window each, as View, Taller
/// Panel and Shorter Panel do.
/// </summary>
/// <remarks>
/// The pane keeps its height as the window is resized (a sash gravity of 1: the tabs take what's
/// gained or lost), and neither pane gets shorter than <see cref="MinimumPaneHeight"/>, so dragging the
/// sash or double-clicking it never hides the pane behind the user's back: View, Panel does. Every
/// member must be called on the GUI thread.
/// </remarks>
internal sealed class BottomPaneSplitter: SplitterWindow {
    /// <summary>The shortest either pane gets, in device-independent pixels.</summary>
    internal const int MinimumPaneHeight = 100;

    /// <summary>
    /// The pane's height before the window has one to take a third of, in device-independent pixels:
    /// about a third of the height the window opens at.
    /// </summary>
    private const int FallbackHeight = 200;

    /// <summary>The pane takes this part of the window until it's given a height: a third.</summary>
    private const int DefaultShare = 3;

    /// <summary>The sash moves by this part of the window with each key: a tenth.</summary>
    private const int StepShare = 10;

    private Window? main;
    private Window? bottom;

    /// <summary>The pane's height while it's hidden, in device-independent pixels; null until it has one.</summary>
    private int? hiddenHeight;

    /// <summary>Creates the splitter in <paramref name="parent"/>, with no pane; <see cref="SetPanes"/> gives it its two.</summary>
    public BottomPaneSplitter(Window parent)
        // The panes follow the sash as it's dragged, rather than a line drawn over them.
        : base(parent, style: SplitterWindowStyle.LiveUpdate | SplitterWindowStyle.ThreeDSash) {
        MinimumPaneSize = FromDip(MinimumPaneHeight);
        SashGravity = 1;
    }

    /// <summary>Raised just before the bottom pane shows, so what it shows can be made then.</summary>
    internal event EventHandler? PaneShowing;

    /// <summary>Whether the bottom pane is shown.</summary>
    internal bool IsPaneShown => IsSplit;

    /// <summary>
    /// The bottom pane's height in device-independent pixels, shown or hidden: what the session keeps;
    /// null while it was never shown or given one. Setting it moves the sash while the pane is shown,
    /// or else gives the height it shows at.
    /// </summary>
    internal int? PaneHeight {
        get => IsSplit ? ToDip(ShownHeight) : hiddenHeight;
        set {
            if (value is <= 0) {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A height is above zero.");
            }

            hiddenHeight = value;
            if (IsSplit && value is { } height) {
                SashPosition = PositionFor(FromDip(height));
            }
        }
    }

    /// <summary>
    /// The bottom pane's share of the window, as a whole percentage, which View, Taller Panel and
    /// Shorter Panel say; 0 while it's hidden.
    /// </summary>
    internal int PanePercentage {
        get {
            var height = ClientSize.Height;
            return IsSplit && height > 0 ? (int)Math.Round(ShownHeight * 100.0 / height, MidpointRounding.AwayFromZero) : 0;
        }
    }

    /// <summary>The pane's height while it's shown, in pixels: what the sash leaves under it.</summary>
    private int ShownHeight => ClientSize.Height - SashPosition - SashSize;

    /// <summary>
    /// Gives the splitter its panes, both its children: <paramref name="mainPane"/> filling it, and
    /// <paramref name="bottomPane"/> under it, hidden until <see cref="ShowPane"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The splitter has its panes already.</exception>
    internal void SetPanes(Window mainPane, Window bottomPane) {
        ArgumentNullException.ThrowIfNull(mainPane);
        ArgumentNullException.ThrowIfNull(bottomPane);
        if (bottom is not null) {
            throw new InvalidOperationException("The splitter has its panes already.");
        }

        main = mainPane;
        bottom = bottomPane;
        bottomPane.Hide();
        Initialize(mainPane);
    }

    /// <summary>
    /// Shows the bottom pane, if it's hidden, as tall as it was, or a third of the window the first
    /// time. The focus stays where it is.
    /// </summary>
    internal void ShowPane() {
        if (IsSplit || main is null || bottom is null) {
            return;
        }

        PaneShowing?.Invoke(this, EventArgs.Empty);
        var height = ClientSize.Height;
        var shown = hiddenHeight is { } shownHeight ? FromDip(shownHeight)
            : height > 0 ? height / DefaultShare
            : FromDip(FallbackHeight);
        SplitHorizontally(main, bottom, PositionFor(shown));
    }

    /// <summary>
    /// Hides the bottom pane, if it's shown, keeping its height for when it shows again. Move the focus
    /// out of it first: a hidden window keeps the focus it had.
    /// </summary>
    internal void HidePane() {
        if (!IsSplit || bottom is null) {
            return;
        }

        hiddenHeight = ToDip(ShownHeight);
        Unsplit(bottom);
    }

    /// <summary>Moves the sash up by a tenth of the window, as far as the editor's shortest.</summary>
    /// <returns>Whether it moved: false while the pane is hidden, or as tall as it gets.</returns>
    internal bool Heighten() => MoveSash(1);

    /// <summary>Moves the sash down by a tenth of the window, as far as the pane's shortest.</summary>
    /// <returns>Whether it moved: false while the pane is hidden, or as short as it gets.</returns>
    internal bool Shorten() => MoveSash(-1);

    /// <summary>
    /// The sash's position for a pane <paramref name="height"/> pixels tall: negative, which wxWidgets
    /// counts from the bottom, so it holds before the window has its size too.
    /// </summary>
    private int PositionFor(int height) => -(height + SashSize);

    /// <summary>Makes the pane a tenth of the window taller (1) or shorter (-1), within each pane's shortest.</summary>
    private bool MoveSash(int direction) {
        if (!IsSplit) {
            return false;
        }

        var height = ClientSize.Height;
        var current = ShownHeight;
        var shortest = MinimumPaneSize;
        var tallest = Math.Max(shortest, height - MinimumPaneSize - SashSize);
        var target = Math.Clamp(current + (direction * Math.Max(1, height / StepShare)), shortest, tallest);
        // A window made shorter than the pane leaves it past its tallest: Taller never shortens.
        if (direction > 0 ? target <= current : target >= current) {
            return false;
        }

        SashPosition = PositionFor(target);
        return ShownHeight != current;
    }
}
