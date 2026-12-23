using WxKit;

namespace Oire.Stilion.Ui.Panes;

/// <summary>One page of the <see cref="BottomPane"/>, as its owner gives it.</summary>
/// <param name="Name">
/// What the session keeps the page by, such as "notifications": never shown nor translated, and the
/// same from one version to the next.
/// </param>
/// <param name="Label">What its tab says, translated.</param>
/// <param name="Window">The page itself, a child of the <see cref="BottomPane"/>.</param>
/// <param name="Focus">
/// Gives the page the focus in its first control, whose name is what a screen reader says as the
/// focus comes to the pane.
/// </param>
internal sealed record BottomPanePage(string Name, string Label, Window Window, Action Focus);
