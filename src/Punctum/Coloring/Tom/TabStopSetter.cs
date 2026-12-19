using WxKit;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// Sets how wide a tab is in a RichEdit text control, through TOM's
/// <c>ITextDocument::SetDefaultTabStop</c>: WxKit's <c>TextStyle.Tabs</c> sets each paragraph's own
/// stops, at most 32 of them, and the default stop is the document's alone.
/// </summary>
/// <remarks>
/// <para>
/// The stop is in points, a tab's columns times the width of a space in the font the text is shown
/// in, so it holds at any DPI; it's set again whenever that font changes. It's set as coloring is: the document frozen, undo suspended, the modified flag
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
    /// Makes a tab in <paramref name="control"/> <paramref name="columns"/> spaces wide, in the font
    /// its text is shown in, wherever a paragraph has no tab stops of its own.
    /// </summary>
    /// <param name="control">A <c>MultiLine</c> <c>Rich2</c> text control.</param>
    /// <param name="columns">How many spaces wide a tab is; 1 or more.</param>
    /// <param name="faceName">The face the text is shown in, such as <c>Cascadia Mono</c>.</param>
    /// <param name="pointSize">The size the text is shown in, in points; above zero.</param>
    /// <exception cref="InvalidOperationException">The control isn't a RichEdit control.</exception>
    public static void Set(TextCtrl control, int columns, string faceName, int pointSize) {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);

        var points = WidthInPoints(control, new string(' ', columns), faceName, pointSize);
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
    /// How wide <paramref name="text"/> is in the font given, as <paramref name="control"/> shows it,
    /// in points: measured whole, so a space's width, a fraction of a pixel, isn't rounded once per
    /// column. The text is styled in its font through <see cref="TextCtrl.SetStyles"/>, never
    /// through the control's own font, so it's measured in a font of its own, at the control's DPI.
    /// </summary>
    /// <param name="control">The control the text is shown in.</param>
    /// <param name="text">The text.</param>
    /// <param name="faceName">The face, such as <c>Cascadia Mono</c>.</param>
    /// <param name="pointSize">The size in points; above zero.</param>
    public static float WidthInPoints(TextCtrl control, string text, string faceName, int pointSize) {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrEmpty(faceName);
        ArgumentOutOfRangeException.ThrowIfLessThan(pointSize, 1);

        using Font font = new(pointSize, FontFamily.Teletype, FontStyle.Normal, FontWeight.Normal, faceName: faceName);
        using ClientDC context = new(control);
        context.Font = font;
        var pixels = context.GetTextExtent(text).Width;
        var dotsPerInch = control.Dpi.Width;
        return dotsPerInch > 0 ? pixels * PointsPerInch / dotsPerInch : pixels;
    }
}
