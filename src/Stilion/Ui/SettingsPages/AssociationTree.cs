using Oire.Stilion.Services.Associations;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// The tree of the File Associations page: the kinds of files, with their types under them, each with a check box of
/// Windows' own. Space, or a click on a box, checks an item or unchecks it; a kind's box follows its types'.
/// </summary>
/// <remarks>
/// <para>
/// Left alone, Windows goes through three states at each press and each click, the part state among them, which isn't the
/// user's to choose. So both are handled here, and Windows never sees them. Left alone too, a click changes an item that
/// isn't the selected one; here it selects the item first, so a screen reader says what was changed.
/// </para>
/// <para>
/// Nothing is selected until the tree first has the focus, when Windows selects the first kind: it tells screen readers that
/// the selected item has the focus even while another control has it, so they'd say it as the user comes to the page.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class AssociationTree {
    private readonly List<FileKindNode> kinds = [];

    /// <summary>Creates the tree in <paramref name="parent"/>, with nothing in it yet.</summary>
    public AssociationTree(Window parent) {
        ArgumentNullException.ThrowIfNull(parent);

        Control = new TreeCtrl(parent, style: TreeCtrlStyle.HasButtons | TreeCtrlStyle.LinesAtRoot | TreeCtrlStyle.HideRoot) {
            AccessibleName = Title,
        };
        // Extensions and programs' names.
        TextDirection.ReadLeftToRight(Control);
        // Before it has any item, or it would take no notice.
        InteropMethods.SendMessage(
            Control.NativeHandle,
            TreeView.SetExtendedStyle,
            TreeView.PartialCheckBoxes,
            TreeView.PartialCheckBoxes
        );
        Control.Destroying += (_, _) => DestroyBoxes(Control.NativeHandle);
        Control.KeyDown += (_, e) => {
            if (e.KeyCode != KeyCode.Space) {
                e.Skip();
                return;
            }

            if (Control.Selection is { } item) {
                Toggle(item);
            }
        };
        // Windows would take the character for the key pressed again.
        Control.CharTyped += (_, e) => {
            if (e.KeyCode != KeyCode.Space) {
                e.Skip();
            }
        };
        Control.LeftDown += OnClick;
        // The second click of two quick ones comes as this alone.
        Control.LeftDoubleClick += OnClick;
    }

    /// <summary>The user checked an item or unchecked it, or tried to.</summary>
    public event EventHandler<AssociationToggle>? Toggled;

    /// <summary>The tree's accessible name, its label's words.</summary>
    public static string Title => _("Files Stilion opens");

    /// <summary>The tree itself.</summary>
    public TreeCtrl Control { get; }

    /// <summary>The kinds, each with its types.</summary>
    public IReadOnlyList<FileKindNode> Kinds => kinds;

    /// <summary>The types of every kind.</summary>
    public IEnumerable<FileTypeNode> Types => kinds.SelectMany(static kind => kind.Types);

    /// <summary>
    /// What an item of a type says: its extension, then the program that has it, when that isn't Stilion, whether its box is
    /// checked or not. That Windows will ask is the page's to say, once for all of them.
    /// </summary>
    /// <remarks>The tree reads left to right, so no name needs a mark in Hebrew, which would stop type-ahead.</remarks>
    public static string TextOf(FileAssociation association) {
        ArgumentNullException.ThrowIfNull(association);

        return association.State is AssociationState.OtherProgram or AssociationState.ChosenOther
            // TRANSLATORS: In place of a program's name that isn't known, after a type of file: ".cs, another program".
            ? $"{association.Extension}, {association.Program ?? _("another program")}"
            : association.Extension;
    }

    /// <summary>Puts the kinds in the tree, collapsed, with what Windows opens each of their types with.</summary>
    /// <param name="associations">The types of every kind, in the kinds' order.</param>
    public void Fill(IReadOnlyList<FileKind> files, IReadOnlyList<FileAssociation> associations) {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(associations);

        using (Control.Freeze()) {
            var root = Control.AddRoot(String.Empty);
            var next = 0;
            foreach (var file in files) {
                FileKindNode kind = new(file);
                kind.Item = Control.AppendItem(root, file.Name, data: kind);
                foreach (var _ in file.Extensions) {
                    FileTypeNode type = new(kind, associations[next++]);
                    type.Item = Control.AppendItem(kind.Item, TextOf(type.Association), data: type);
                    Control.SetItemState(type.Item, (int)StateOf(type));
                    kind.Types.Add(type);
                }

                Control.SetItemState(kind.Item, (int)kind.State);
                kinds.Add(kind);
            }
        }
    }

    /// <summary>
    /// Shows what was read anew of every type, in the order of <see cref="Types"/>; with <paramref name="keepsChanges"/>,
    /// not for those the user changed.
    /// </summary>
    public void Show(IReadOnlyList<FileAssociation> associations, bool keepsChanges) {
        ArgumentNullException.ThrowIfNull(associations);

        foreach (var (type, association) in Types.Zip(associations)) {
            if (!keepsChanges || !type.IsChanged) {
                type.Association = association;
                type.IsChecked = association.IsChecked;
            }
        }

        foreach (var kind in kinds) {
            Show(kind);
        }
    }

    /// <summary>Checks <paramref name="type"/>, which the user asked for elsewhere, unless only Windows can change it.</summary>
    public void Check(FileTypeNode type) {
        ArgumentNullException.ThrowIfNull(type);

        if (!type.Association.IsChosen) {
            type.IsChecked = true;
            Show(type.Kind);
        }
    }

    /// <summary>
    /// Takes the pictures of the check boxes from the tree and frees them: Windows makes them for each tree, and leaves that
    /// to the app (https://devblogs.microsoft.com/oldnewthing/20171128-00/?p=97475).
    /// </summary>
    private static void DestroyBoxes(nint tree) {
        var boxes = InteropMethods.SendMessage(tree, TreeView.SetImageList, TreeView.StateImages, 0);
        if (boxes != 0) {
            NativeMethods.DestroyImageList(boxes);
        }
    }

    private static TreeCheckState StateOf(FileTypeNode type) => type.IsChecked ? TreeCheckState.Checked : TreeCheckState.Unchecked;

    private void OnClick(object? sender, MouseEventArgs e) {
        TreeHitTest place = new() { X = e.Position.X, Y = e.Position.Y };
        NativeMethods.SendMessage(Control.NativeHandle, TreeView.HitTest, 0, ref place);
        if ((place.Flags & TreeView.OnItemStateIcon) == 0) {
            e.Skip();
            return;
        }

        // Before the focus comes, so a screen reader says this item alone.
        InteropMethods.SendMessage(Control.NativeHandle, TreeView.SelectItem, TreeView.Caret, place.Item);
        Control.SetFocus();
        if (Control.Selection is { } item) {
            Toggle(item);
        }
    }

    /// <summary>
    /// Checks the item, or unchecks it when it's checked already. A kind is checked unless every type the user can change
    /// here is: otherwise one of those left to Windows would keep the kind from ever being unchecked.
    /// </summary>
    private void Toggle(TreeItemId item) {
        var (kind, types) = Control.GetItemData(item) switch {
            FileTypeNode type => (type.Kind, [type]),
            FileKindNode whole => (whole, whole.Types),
            _ => throw new InvalidOperationException("The tree has an item that stands for nothing."),
        };
        var free = types.FindAll(static type => !type.Association.IsChosen);
        var isChecked = (free.Count > 0 ? free : types).Exists(static type => !type.IsChecked);
        var changed = free.FindAll(type => type.IsChecked != isChecked);
        foreach (var type in changed) {
            type.IsChecked = isChecked;
        }

        Show(kind);
        Toggled?.Invoke(this, new AssociationToggle(
            isChecked && changed.Exists(static type => type.Association.State == AssociationState.OtherProgram),
            [.. types.Where(type => type.IsChecked != isChecked).Select(static type => type.Association)]
        ));
    }

    /// <summary>Shows the boxes and the texts of a kind and its types, writing only what changed: screen readers hear of each.</summary>
    private void Show(FileKindNode kind) {
        ShowState(kind.Item, kind.State);
        foreach (var type in kind.Types) {
            ShowState(type.Item, StateOf(type));
            var text = TextOf(type.Association);
            if (Control.GetItemText(type.Item) != text) {
                Control.SetItemText(type.Item, text);
            }
        }
    }

    private void ShowState(TreeItemId item, TreeCheckState state) {
        if (Control.GetItemState(item) != (int)state) {
            Control.SetItemState(item, (int)state);
        }
    }
}
