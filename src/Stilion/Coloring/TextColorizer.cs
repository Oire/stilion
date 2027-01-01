using WxKit;

namespace Oire.Stilion.Coloring;

/// <summary>
/// Colors a RichEdit text control through WxKit's <see cref="TextCtrl.SetStyles"/>, which leaves
/// editing alone: the text, the selection, the insertion point and the scroll position stay as they
/// are, no color goes into the undo history, the modified flag is kept, no
/// <see cref="TextCtrl.TextChanged"/> is raised, and the control is drawn once, when every color is
/// set. Colors never go through <see cref="TextCtrl.SetStyle"/>, which is undoable and marks the
/// control modified.
/// </summary>
/// <remarks>
/// <para>
/// On Windows, WxKit's native shim does it through the control's Text Object Model: one range moved
/// from run to run, the document frozen, undo suspended, the modified flag saved and put back, and
/// <c>ENM_CHANGE</c> off, each undone however coloring ends (trypsynth/wxkit#38). A view scrolled part
/// way into a line stays there, and a read-only control stays read-only. It releases what it takes
/// from the control itself.
/// </para>
/// <para>
/// Every member must be called on the GUI thread, as every WxKit member is.
/// </para>
/// </remarks>
/// <param name="control">A <c>MultiLine</c> <c>Rich2</c> text control.</param>
internal sealed class TextColorizer(TextCtrl control) {
    /// <summary>
    /// How many characters are given a font at once. RichEdit goes through the runs of a stretch, one for each word of another
    /// script, in a time that grows with their square: at once, a megabyte of Russian takes over a minute, and in
    /// stretches of this length 0.2 seconds.
    /// </summary>
    private const int FontStretchLength = 512;

    private readonly TextCtrl control = control ?? throw new ArgumentNullException(nameof(control));

    /// <summary>One style for each color: WxKit sends each distinct style to the control once per call.</summary>
    private readonly Dictionary<int, TextStyle> styles = [];

    private readonly List<TextStyleRange> ranges = [];

    /// <summary>The style <see cref="SetFont"/> set last, kept for the next.</summary>
    private TextStyle? fontStyle;

    /// <summary>
    /// Sets each run's color, all in one <see cref="TextCtrl.SetStyles"/> call. When a run is outside
    /// the text, or the runs throw, no color is set.
    /// </summary>
    /// <param name="runs">The runs; their starts are positions in the control. Empty runs are skipped.</param>
    /// <exception cref="ArgumentOutOfRangeException">A run isn't within the text.</exception>
    /// <exception cref="InvalidOperationException">The control isn't a multi-line Rich2 control.</exception>
    public void Apply(IEnumerable<ColorRun> runs) {
        ArgumentNullException.ThrowIfNull(runs);

        ranges.Clear();
        try {
            foreach (var run in runs) {
                if (run.Length > 0) {
                    ranges.Add(new TextStyleRange(run.Start..(run.Start + run.Length), StyleOf(run.Color)));
                }
            }

            if (ranges.Count > 0) {
                Style(ranges);
            }
        } finally {
            ranges.Clear();
        }
    }

    /// <summary>
    /// Colors the whole text, as <see cref="Apply"/> colors a run: for a theme's default foreground,
    /// so text no run has colored yet isn't left in the control's own color.
    /// </summary>
    /// <remarks>
    /// <see cref="TextCtrl.SetStyles"/> reaches the text up to <see cref="TextCtrl.LastPosition"/>,
    /// not RichEdit's final paragraph mark after it: text written after a final line break, or into
    /// an empty control, takes that mark's format, the control's own color, until it's colored.
    /// </remarks>
    /// <param name="color">The color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>).</param>
    /// <exception cref="InvalidOperationException">The control isn't a multi-line Rich2 control.</exception>
    public void SetDefaultColor(int color) => Style([new TextStyleRange(0..control.LastPosition, StyleOf(color))]);

    /// <summary>
    /// Shows the text from <paramref name="start"/> to <paramref name="end"/> in a font, through
    /// <see cref="TextCtrl.SetStyles"/>, as a color is set: its colors stay as they are. Never through
    /// the control's own font, which wxWidgets sets with <c>WM_SETFONT</c> and <c>EM_SETCHARFORMAT</c>,
    /// through the undo history.
    /// </summary>
    /// <param name="start">Where the text starts, from 0.</param>
    /// <param name="end">Where it ends, up to <see cref="TextCtrl.LastPosition"/>.</param>
    /// <param name="faceName">The font's face, such as <c>Cascadia Mono</c>.</param>
    /// <param name="pointSize">The font's size in points; above zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range isn't within the text.</exception>
    /// <exception cref="InvalidOperationException">The control isn't a multi-line Rich2 control.</exception>
    public void SetFont(int start, int end, string faceName, int pointSize) {
        ArgumentException.ThrowIfNullOrEmpty(faceName);
        ArgumentOutOfRangeException.ThrowIfLessThan(pointSize, 1);

        if (fontStyle is not { } style || style.FaceName != faceName || style.FontSize != pointSize) {
            style = new TextStyle { FaceName = faceName, FontSize = pointSize };
            fontStyle = style;
        }

        ranges.Clear();
        try {
            for (var at = start; at < end; at += FontStretchLength) {
                ranges.Add(new TextStyleRange(at..Math.Min(at + FontStretchLength, end), style));
            }

            // An empty stretch says too whether the control can be styled.
            Style(ranges.Count > 0 ? ranges : [new TextStyleRange(start..end, style)]);
        } finally {
            ranges.Clear();
        }
    }

    /// <summary>Reads back the color of the character at <paramref name="position"/>.</summary>
    /// <param name="position">A position in the control, from 0 to <see cref="TextCtrl.LastPosition"/>.</param>
    /// <returns>The color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position isn't within the text.</exception>
    /// <exception cref="InvalidOperationException">The control reports no color there.</exception>
    public int GetColor(int position) {
        var color = control.GetStyle(position)?.ForegroundColor
            ?? throw new InvalidOperationException($"The text control reports no color at {position}.");
        return color.R | (color.G << 8) | (color.B << 16);
    }

    /// <summary>A <c>COLORREF</c> (<c>0x00BBGGRR</c>) as a <see cref="Color"/>.</summary>
    /// <param name="colorRef">The color as a <c>COLORREF</c>.</param>
    public static Color ToColor(int colorRef) =>
        new((byte)(colorRef & 0xFF), (byte)((colorRef >> 8) & 0xFF), (byte)((colorRef >> 16) & 0xFF));

    private TextStyle StyleOf(int color) {
        if (!styles.TryGetValue(color, out var style)) {
            style = new TextStyle { ForegroundColor = ToColor(color) };
            styles.Add(color, style);
        }

        return style;
    }

    private void Style(IEnumerable<TextStyleRange> styled) {
        if (!control.SetStyles(styled)) {
            throw new InvalidOperationException(
                "Coloring: the text control can't style its text; it isn't a multi-line Rich2 control."
            );
        }
    }
}
