using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// Moves the focus between the main window's panes: F6 to the next pane shown, Shift+F6 to the
/// previous one, round in the order they're given (the explorer, the editor and the bottom
/// pane), hidden panes skipped; Escape in a pane other than the editor goes back to the editor.
/// </summary>
/// <remarks>
/// <para>
/// Each pane takes the focus in the control a screen reader names it by (<see cref="NavigatedPane.Focus"/>):
/// the explorer's tree, named "Explorer", and the editor, named after its document, or the empty
/// area, named after what it says, with no document open, and the bottom pane's current page in its
/// first control. So the screen reader says which pane
/// the focus went to, and the move needs no announcement of its own. With one pane shown, F6 has
/// nowhere to go, which is said.
/// </para>
/// <para>
/// Escape is left to the explorer's rename field, whose edit it cancels.
/// Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class PaneNavigator {
    private readonly IReadOnlyList<NavigatedPane> panes;
    private readonly NavigatedPane editor;
    private readonly IAnnouncer announcer;

    /// <param name="panes">The panes, in the order F6 goes through them; the editor among them.</param>
    /// <param name="editor">The editor's pane, which Escape goes back to; it's always shown.</param>
    /// <param name="announcer">Says that F6 has nowhere to go.</param>
    /// <exception cref="ArgumentException">The editor isn't among the panes.</exception>
    public PaneNavigator(IReadOnlyList<NavigatedPane> panes, NavigatedPane editor, IAnnouncer announcer) {
        ArgumentNullException.ThrowIfNull(panes);
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(announcer);
        if (!panes.Contains(editor)) {
            throw new ArgumentException("The editor's pane isn't among the panes.", nameof(editor));
        }

        this.panes = panes;
        this.editor = editor;
        this.announcer = announcer;
    }

    /// <summary>The pane the focus is in; null when it's in none, such as in nothing at all.</summary>
    public NavigatedPane? Current => PaneOf(Window.FindFocus());

    /// <summary>F6: the next pane shown takes the focus, after the last the first.</summary>
    public void Next() => Move(1);

    /// <summary>Shift+F6: the previous pane shown takes the focus, before the first the last.</summary>
    public void Previous() => Move(-1);

    /// <summary>Gives the editor the focus.</summary>
    public void FocusEditor() => editor.Focus();

    /// <summary>
    /// Takes Escape, pressed with no modifier, in a pane other than the editor, outside the explorer's
    /// rename field: the editor takes the focus.
    /// </summary>
    /// <returns>Whether the key was taken; one that wasn't goes on to the focused control.</returns>
    public bool HandleKey(KeyCode key, KeyModifiers modifiers) {
        if (key != KeyCode.Escape || modifiers != KeyModifiers.None) {
            return false;
        }

        var focused = Window.FindFocus();
        // The explorer's rename field cancels its edit with Escape.
        if (focused is null || IsRenameField(focused) || PaneOf(focused) is not { } pane || ReferenceEquals(pane, editor)) {
            return false;
        }

        editor.Focus();
        return true;
    }

    /// <summary>
    /// Whether <paramref name="window"/> is the field a tree made over an item's label, such as the explorer's
    /// rename field, whose edit Escape cancels.
    /// </summary>
    internal static bool IsRenameField(Window? window) => window is TextCtrl { Parent: TreeCtrl };

    /// <summary>
    /// Gives the focus to the pane <paramref name="step"/> panes on among those shown, 1 forward or -1
    /// back; to the editor when the focus is in no pane; or says there's no other pane.
    /// </summary>
    private void Move(int step) {
        List<NavigatedPane> shown = [.. panes.Where(pane => ReferenceEquals(pane, editor) || pane.Window.IsShown)];
        var index = Current is { } current ? shown.IndexOf(current) : -1;
        if (index < 0) {
            editor.Focus();
            return;
        }

        if (shown.Count == 1) {
            // TRANSLATORS: Said for Next Pane or Previous Pane, when only the editor is there.
            announcer.Announce(_("No other pane is shown."), AnnouncementPriority.Medium);
            return;
        }

        shown[(index + step + shown.Count) % shown.Count].Focus();
    }

    /// <summary>The pane <paramref name="window"/> is, or is in; null for none.</summary>
    private NavigatedPane? PaneOf(Window? window) =>
        window is null
            ? null
            : panes.FirstOrDefault(pane => ReferenceEquals(pane.Window, window) || pane.Window.IsDescendant(window));
}
