using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// The main window's splitter: the side bar, the explorer, on the left, and the editor tabs filling
/// the rest. The side bar is hidden by unsplitting, never destroyed, and shown again as wide as it
/// was. Its sash moves with the mouse, and with the keyboard through <see cref="Widen"/> and
/// <see cref="Narrow"/>, by a tenth of the window each, as View, Wider Side Bar and Narrower Side Bar do.
/// </summary>
/// <remarks>
/// <para>
/// Phase 2's bottom pane goes under the tabs in a second splitter, split horizontally, which takes the
/// tabs' place on the right (<see cref="SplitterWindow.ReplaceWindow"/>); this one stays as it is.
/// </para>
/// <para>
/// The side bar keeps its width as the window is resized (a sash gravity of 0), and neither pane gets
/// narrower than <see cref="MinimumPaneWidth"/>, so dragging the sash or double-clicking it never
/// hides the side bar behind the user's back: View, Explorer does. Every member must be called on
/// the GUI thread.
/// </para>
/// </remarks>
internal sealed class SideBarSplitter: SplitterWindow {
    /// <summary>The narrowest either pane gets, in device-independent pixels.</summary>
    internal const int MinimumPaneWidth = 100;

    /// <summary>
    /// The side bar's width before the window has one to take a quarter of, in device-independent
    /// pixels: a quarter of the width the window opens at.
    /// </summary>
    private const int FallbackWidth = 225;

    /// <summary>The side bar takes this part of the window until it's given a width: a quarter.</summary>
    private const int DefaultShare = 4;

    /// <summary>The sash moves by this part of the window with each key: a tenth.</summary>
    private const int StepShare = 10;

    private Window? sideBar;
    private Window? main;

    /// <summary>The side bar's width while it's hidden, in device-independent pixels; null until it has one.</summary>
    private int? hiddenWidth;

    /// <summary>Creates the splitter in <paramref name="parent"/>, with no pane; <see cref="SetPanes"/> gives it its two.</summary>
    public SideBarSplitter(Window parent)
        // The panes follow the sash as it's dragged, rather than a line drawn over them.
        : base(parent, style: SplitterWindowStyle.LiveUpdate | SplitterWindowStyle.ThreeDSash) {
        MinimumPaneSize = FromDip(MinimumPaneWidth);
        SashGravity = 0;
    }

    /// <summary>Whether the side bar is shown.</summary>
    internal bool IsSideBarShown => IsSplit;

    /// <summary>
    /// The side bar's width in device-independent pixels, shown or hidden: what the session keeps
    /// (Task 27); null while it was never shown or given one. Setting it moves the sash while the side
    /// bar is shown, or else gives the width it shows at.
    /// </summary>
    internal int? SideBarWidth {
        get => IsSplit ? ToDip(SashPosition) : hiddenWidth;
        set {
            if (value is <= 0) {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A width is above zero.");
            }

            hiddenWidth = value;
            if (IsSplit && value is { } width) {
                SashPosition = FromDip(width);
            }
        }
    }

    /// <summary>
    /// The side bar's share of the window, as a whole percentage, which View, Wider Side Bar and
    /// Narrower Side Bar say; 0 while it's hidden.
    /// </summary>
    internal int SideBarPercentage {
        get {
            var width = ClientSize.Width;
            return IsSplit && width > 0 ? (int)Math.Round(SashPosition * 100.0 / width, MidpointRounding.AwayFromZero) : 0;
        }
    }

    /// <summary>
    /// Gives the splitter its panes, both its children: <paramref name="sideBar"/> on the left, hidden
    /// until <see cref="ShowSideBar"/>, and <paramref name="mainPane"/> filling the rest.
    /// </summary>
    /// <exception cref="InvalidOperationException">The splitter has its panes already.</exception>
    internal void SetPanes(Window sideBar, Window mainPane) {
        ArgumentNullException.ThrowIfNull(sideBar);
        ArgumentNullException.ThrowIfNull(mainPane);
        if (this.sideBar is not null) {
            throw new InvalidOperationException("The splitter has its panes already.");
        }

        this.sideBar = sideBar;
        main = mainPane;
        sideBar.Hide();
        Initialize(mainPane);
    }

    /// <summary>
    /// Shows the side bar, if it's hidden, as wide as it was, or a quarter of the window the first
    /// time. The focus stays where it is.
    /// </summary>
    internal void ShowSideBar() {
        if (IsSplit || sideBar is null || main is null) {
            return;
        }

        var width = ClientSize.Width;
        var position = hiddenWidth is { } shownWidth ? FromDip(shownWidth)
            : width > 0 ? width / DefaultShare
            : FromDip(FallbackWidth);
        SplitVertically(sideBar, main, position);
    }

    /// <summary>
    /// Hides the side bar, if it's shown, keeping its width for when it shows again. Move the focus
    /// out of it first: a hidden window keeps the focus it had.
    /// </summary>
    internal void HideSideBar() {
        if (!IsSplit || sideBar is null) {
            return;
        }

        hiddenWidth = ToDip(SashPosition);
        Unsplit(sideBar);
    }

    /// <summary>Moves the sash right by a tenth of the window, as far as the editor's narrowest.</summary>
    /// <returns>Whether it moved: false while the side bar is hidden, or as wide as it gets.</returns>
    internal bool Widen() => MoveSash(1);

    /// <summary>Moves the sash left by a tenth of the window, as far as the side bar's narrowest.</summary>
    /// <returns>Whether it moved: false while the side bar is hidden, or as narrow as it gets.</returns>
    internal bool Narrow() => MoveSash(-1);

    /// <summary>Moves the sash a tenth of the window right (1) or left (-1), within each pane's narrowest.</summary>
    private bool MoveSash(int direction) {
        if (!IsSplit) {
            return false;
        }

        var width = ClientSize.Width;
        var current = SashPosition;
        var narrowest = MinimumPaneSize;
        var widest = Math.Max(narrowest, width - MinimumPaneSize - SashSize);
        var target = Math.Clamp(current + (direction * Math.Max(1, width / StepShare)), narrowest, widest);
        // A window made smaller than the side bar leaves the sash past its widest: Wider never narrows.
        if (direction > 0 ? target <= current : target >= current) {
            return false;
        }

        SashPosition = target;
        return SashPosition != current;
    }
}
