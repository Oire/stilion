using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// A splitter of the main window: a pane on one side, the side bar on the left or the bottom pane under the
/// editor tabs, and what fills the rest. The pane is hidden by unsplitting, never destroyed, and shown again as
/// large as it was. Its sash moves with the mouse, and with the keyboard through <see cref="Enlarge"/> and
/// <see cref="Shrink"/>, by a tenth of the window each, as View, Wider Side Bar and Taller Panel do.
/// </summary>
/// <remarks>
/// <para>
/// The pane's size is its width on the left, its height at the bottom. It keeps it as the window is resized, the
/// rest taking what's gained or lost, and neither gets smaller than <see cref="SmallestPane"/>, so dragging the
/// sash or double-clicking it never hides the pane behind the user's back: View, Explorer and View, Panel do.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class PaneSplitter: SplitterWindow {
    /// <summary>The smallest either part gets, in device-independent pixels.</summary>
    internal const int SmallestPane = 100;

    /// <summary>The sash moves by this part of the window with each key: a tenth.</summary>
    private const int StepShare = 10;

    /// <summary>Whether the pane is under the rest, rather than on its left.</summary>
    private readonly bool isAtBottom;

    private readonly int defaultShare;
    private readonly int fallbackSize;

    private Window? main;
    private Window? pane;

    /// <summary>The pane's size while it's hidden, in device-independent pixels; null until it has one.</summary>
    private int? hiddenSize;

    /// <summary>Creates the splitter in <paramref name="parent"/>, with nothing in it; <see cref="SetPanes"/> gives it its two parts.</summary>
    /// <param name="parent">The window it's in.</param>
    /// <param name="side">Where the pane goes: <see cref="Direction.Left"/> or <see cref="Direction.Bottom"/>.</param>
    /// <param name="defaultShare">The pane takes this part of the window until it's given a size, such as 4 for a quarter.</param>
    /// <param name="fallbackSize">
    /// Its size before the window has one to take that part of, in device-independent pixels.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">Another side was asked for.</exception>
    public PaneSplitter(Window parent, Direction side, int defaultShare, int fallbackSize)
        // The panes follow the sash as it's dragged, rather than a line drawn over them.
        : base(parent, style: SplitterWindowStyle.LiveUpdate | SplitterWindowStyle.ThreeDSash) {
        if (side is not (Direction.Left or Direction.Bottom)) {
            throw new ArgumentOutOfRangeException(nameof(side), side, "A pane goes on the left or at the bottom.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(defaultShare);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fallbackSize);

        isAtBottom = side == Direction.Bottom;
        this.defaultShare = defaultShare;
        this.fallbackSize = fallbackSize;
        MinimumPaneSize = FromDip(SmallestPane);
        SashGravity = isAtBottom ? 1 : 0;
    }

    /// <summary>Raised just before the pane shows, so what it shows can be made then.</summary>
    internal event EventHandler? PaneShowing;

    /// <summary>Whether the pane is shown.</summary>
    internal bool IsPaneShown => IsSplit;

    /// <summary>
    /// The pane's size in device-independent pixels, shown or hidden: what the session keeps; null while it was
    /// never shown or given one. Setting it moves the sash while the pane is shown, or else gives the size it
    /// shows at.
    /// </summary>
    internal int? PaneSize {
        get => IsSplit ? ToDip(ShownSize) : hiddenSize;
        set {
            if (value is <= 0) {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A size is above zero.");
            }

            hiddenSize = value;
            if (IsSplit && value is { } size) {
                SashPosition = PositionFor(FromDip(size));
            }
        }
    }

    /// <summary>
    /// The pane's share of the window, as a whole percentage, which View, Wider Side Bar and Taller Panel say; 0
    /// while it's hidden.
    /// </summary>
    internal int PanePercentage =>
        IsSplit && Room > 0 ? (int)Math.Round(ShownSize * 100.0 / Room, MidpointRounding.AwayFromZero) : 0;

    /// <summary>What the pane and the rest share, in pixels.</summary>
    private int Room => isAtBottom ? ClientSize.Height : ClientSize.Width;

    /// <summary>The pane's size while it's shown, in pixels: what the sash leaves on its side.</summary>
    private int ShownSize => isAtBottom ? Room - SashPosition - SashSize : SashPosition;

    /// <summary>
    /// Gives the splitter its two parts, both its children: <paramref name="mainPane"/> filling it, and
    /// <paramref name="sidePane"/> beside it, hidden until <see cref="ShowPane"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The splitter has them already.</exception>
    internal void SetPanes(Window mainPane, Window sidePane) {
        ArgumentNullException.ThrowIfNull(mainPane);
        ArgumentNullException.ThrowIfNull(sidePane);
        if (pane is not null) {
            throw new InvalidOperationException("The splitter has its panes already.");
        }

        main = mainPane;
        pane = sidePane;
        sidePane.Hide();
        Initialize(mainPane);
    }

    /// <summary>
    /// Shows the pane, if it's hidden, as large as it was, or with its default share of the window the first
    /// time. The focus stays where it is.
    /// </summary>
    internal void ShowPane() {
        if (IsSplit || main is null || pane is null) {
            return;
        }

        PaneShowing?.Invoke(this, EventArgs.Empty);
        var position = PositionFor(hiddenSize is { } size ? FromDip(size) : Room > 0 ? Room / defaultShare : FromDip(fallbackSize));
        if (isAtBottom) {
            SplitHorizontally(main, pane, position);
        } else {
            SplitVertically(pane, main, position);
        }
    }

    /// <summary>
    /// Hides the pane, if it's shown, keeping its size for when it shows again. Move the focus out of it first: a
    /// hidden window keeps the focus it had.
    /// </summary>
    internal void HidePane() {
        if (!IsSplit || pane is null) {
            return;
        }

        hiddenSize = ToDip(ShownSize);
        Unsplit(pane);
    }

    /// <summary>Makes the pane a tenth of the window larger, as far as the rest's smallest.</summary>
    /// <returns>Whether it changed: false while the pane is hidden, or as large as it gets.</returns>
    internal bool Enlarge() => MoveSash(1);

    /// <summary>Makes the pane a tenth of the window smaller, as far as its smallest.</summary>
    /// <returns>Whether it changed: false while the pane is hidden, or as small as it gets.</returns>
    internal bool Shrink() => MoveSash(-1);

    /// <summary>
    /// The sash's position for a pane of <paramref name="size"/> pixels; at the bottom it's negative, which
    /// wxWidgets counts from there, so it holds before the window has its size too.
    /// </summary>
    private int PositionFor(int size) => isAtBottom ? -(size + SashSize) : size;

    /// <summary>Makes the pane a tenth of the window larger (1) or smaller (-1), within each part's smallest.</summary>
    private bool MoveSash(int direction) {
        if (!IsSplit) {
            return false;
        }

        var current = ShownSize;
        var smallest = MinimumPaneSize;
        var largest = Math.Max(smallest, Room - MinimumPaneSize - SashSize);
        var target = Math.Clamp(current + (direction * Math.Max(1, Room / StepShare)), smallest, largest);
        // A window made smaller than the pane leaves it past its largest: larger never makes it smaller.
        if (direction > 0 ? target <= current : target >= current) {
            return false;
        }

        SashPosition = PositionFor(target);
        return ShownSize != current;
    }
}
