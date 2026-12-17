using WxKit;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// Sets how wide a tab is in a RichEdit text control, through TOM's
/// <c>ITextDocument::SetDefaultTabStop</c>: WxKit's <c>TextStyle.Tabs</c> sets each paragraph's own
/// stops, at most 32 of them, and the default stop is the document's alone.
/// </summary>
/// <remarks>
/// <para>
/// The stop is in points, a tab's columns times the width of a space in the control's font, so it
/// holds at any DPI. It's set as coloring is: the document frozen, undo suspended, the modified flag
/// kept and <c>ENM_CHANGE</c> off (<see cref="TomDocument.Quietly"/>), so the text, the selection,
/// the undo history and the modified flag stay as they were, and no
/// <see cref="TextCtrl.TextChanged"/> is raised.
/// </para>
/// <para>
/// WxKit's next release has <c>TextCtrl.SetDefaultTabInterval</c> (trypsynth/wxkit#40), which does
/// this; then this class, and <see cref="ITextDocument"/>'s tab stop slots, go.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal static class TabStopSetter {
    /// <summary>Points in an inch.</summary>
    private const float PointsPerInch = 72f;

    /// <summary>
    /// Makes a tab in <paramref name="control"/> <paramref name="columns"/> spaces wide, in the
    /// control's font, wherever a paragraph has no tab stops of its own.
    /// </summary>
    /// <param name="control">A <c>MultiLine</c> <c>Rich2</c> text control.</param>
    /// <param name="columns">How many spaces wide a tab is; 1 or more.</param>
    /// <exception cref="InvalidOperationException">The control isn't a RichEdit control.</exception>
    public static void Set(TextCtrl control, int columns) {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);

        var points = WidthInPoints(control, new string(' ', columns));
        using var tom = TomDocument.Attach(control);
        tom.Quietly(() => tom.Document.SetDefaultTabStop(points));
    }

    /// <summary>The distance between <paramref name="control"/>'s default tab stops, in points.</summary>
    /// <exception cref="InvalidOperationException">The control isn't a RichEdit control.</exception>
    public static float Get(TextCtrl control) {
        ArgumentNullException.ThrowIfNull(control);

        using var tom = TomDocument.Attach(control);
        return tom.Document.GetDefaultTabStop();
    }

    /// <summary>
    /// How wide <paramref name="text"/> is in <paramref name="control"/>'s font, in points: measured
    /// whole, so a space's width, a fraction of a pixel, isn't rounded once per column.
    /// </summary>
    public static float WidthInPoints(TextCtrl control, string text) {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(text);

        var pixels = control.GetTextExtent(text).Width;
        var dotsPerInch = control.Dpi.Width;
        return dotsPerInch > 0 ? pixels * PointsPerInch / dotsPerInch : pixels;
    }
}
