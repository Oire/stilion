using Oire.Punctum.Ui.Commands;
using WxKit;

namespace Oire.Punctum.Ui;

/// <summary>
/// The editor's context menu: Undo and Redo, then Cut, Copy, Paste and Delete, then Select All, each
/// running its command from the window's <see cref="CommandCatalog"/>, so it does what its item on
/// the Edit menu does, Paste in plain text included. Later phases' items (Go to Definition and the
/// rest, Phase 3) join it from the catalog.
/// </summary>
/// <remarks>
/// <para>
/// It opens on wxWidgets' context menu event, once for each right click, Shift+F10 or Applications
/// key: wxWidgets raises the event for a right click itself, on the button's release, which then
/// never reaches RichEdit, and for the keys from <c>WM_CONTEXTMENU</c>, which it handles before
/// RichEdit would; the editor's <c>RichEditOleCallback</c> gives RichEdit no menu of its own. From
/// the mouse it opens where the click was, from the keyboard below the insertion point, or at the
/// editor's top left corner when the insertion point is out of view.
/// </para>
/// <para>
/// Its items are enabled as their commands can be done when it opens, and show their shortcuts.
/// Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class EditorContextMenu {
    /// <summary>The commands on the menu, in order, a separator between one group and the next.</summary>
    private static readonly CommandId[][] Groups = [
        [CommandId.Undo, CommandId.Redo],
        [CommandId.Cut, CommandId.Copy, CommandId.Paste, CommandId.Delete],
        [CommandId.SelectAll],
    ];

    private readonly TextCtrl editor;
    private readonly CommandCatalog catalog;

    /// <summary>Gives <paramref name="editor"/> its context menu, of <paramref name="catalog"/>'s commands.</summary>
    public EditorContextMenu(TextCtrl editor, CommandCatalog catalog) {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(catalog);

        this.editor = editor;
        this.catalog = catalog;
        editor.ContextMenu += OnContextMenu;
    }

    /// <summary>How many times the menu has opened, for tests.</summary>
    internal int TimesShown { get; private set; }

    /// <summary>Where the menu last opened, in the editor's client coordinates, for tests.</summary>
    internal Point LastPosition { get; private set; } = Point.Default;

    /// <summary>
    /// The menu as it would open now: an item for each of its commands the catalog has, enabled when
    /// the command can be done, each running its command through the catalog. The caller disposes it.
    /// </summary>
    internal Menu Build() {
        Menu menu = new();
        var isFirstGroup = true;
        foreach (var group in Groups) {
            var commands = group.Select(catalog.Find).OfType<AppCommand>().ToList();
            if (commands.Count == 0) {
                continue;
            }

            if (!isFirstGroup) {
                menu.AppendSeparator();
            }

            isFirstGroup = false;
            foreach (var command in commands) {
                var id = command.Id;
                var item = menu.Append((int)id, command.MenuLabel);
                item.IsEnabled = command.CanRun;
                item.Click += (_, _) => catalog.Run(id);
            }
        }

        return menu;
    }

    /// <summary>
    /// Where the menu opens from the keyboard, in the editor's client coordinates: below the
    /// insertion point, or the top left corner when the insertion point is out of view.
    /// </summary>
    internal Point FindKeyboardPosition() {
        var caret = editor.PositionToCoords(editor.InsertionPoint);
        var client = editor.ClientSize;
        var below = new Point(caret.X, caret.Y + editor.CharHeight);
        var isInView = caret != Point.Default
            && caret.X >= 0 && caret.X < client.Width
            && caret.Y >= 0 && caret.Y < client.Height;
        if (!isInView) {
            return new Point(0, 0);
        }

        return below with { Y = Math.Min(below.Y, Math.Max(0, client.Height - 1)) };
    }

    /// <summary>
    /// Opens the menu where the event says, or from the keyboard below the insertion point, and
    /// takes the event, so neither wxWidgets nor RichEdit opens another.
    /// </summary>
    private void OnContextMenu(object? sender, ContextMenuEventArgs e) {
        var position = e.Position == Point.Default ? FindKeyboardPosition() : editor.ScreenToClient(e.Position);
        using var menu = Build();
        TimesShown++;
        LastPosition = position;
        // Modal: the item chosen runs its command before it returns.
        editor.PopupMenu(menu, position);
    }
}
