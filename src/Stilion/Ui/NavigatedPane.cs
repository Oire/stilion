using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// A pane of the main window that F6 and Shift+F6 move the focus to (<see cref="PaneNavigator"/>):
/// the window that holds it, which is skipped while it's hidden, and what gives it the focus.
/// </summary>
/// <param name="Window">The pane's window; the focus is in the pane while it's in this window or one inside it.</param>
/// <param name="Focus">
/// Gives the pane the focus, in the control a screen reader names it by: the explorer's tree, named
/// "Explorer", or the current editor, named after its document.
/// </param>
internal sealed record NavigatedPane(Window Window, Action Focus);
