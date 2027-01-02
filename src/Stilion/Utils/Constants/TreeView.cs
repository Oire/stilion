namespace Oire.Stilion.Utils.Constants;

/// <summary>The tree view control's messages Stilion sends, and the styles it sets (<c>CommCtrl.h</c>).</summary>
internal static class TreeView {
    /// <summary>
    /// <c>TVM_GETEDITCONTROL</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 15</c>): the field a label is being
    /// edited in, which is there already when <c>TVN_BEGINLABELEDIT</c> is sent, or 0.
    /// </summary>
    public const int GetEditControl = 0x110F;

    /// <summary><c>TVM_GETNEXTITEM</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 10</c>): the item a <c>TVGN_</c> value names.</summary>
    public const int GetNextItem = 0x110A;

    /// <summary>
    /// <c>TVM_SELECTITEM</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 11</c>): with <see cref="FirstVisible"/>, scrolls so that an
    /// item is the first one shown, and selects nothing.
    /// </summary>
    public const int SelectItem = 0x110B;

    /// <summary><c>TVGN_ROOT</c> (<c>CommCtrl.h</c>): the first item at the top level.</summary>
    public const int Root = 0x0000;

    /// <summary><c>TVGN_FIRSTVISIBLE</c> (<c>CommCtrl.h</c>): the first item shown.</summary>
    public const int FirstVisible = 0x0005;

    /// <summary>
    /// <c>TVS_RTLREADING</c> (<c>CommCtrl.h</c>): a tree's style, its text read the other way than its parent's.
    /// </summary>
    public const int RtlReading = 0x0040;

    /// <summary>
    /// <c>TVM_SETEXTENDEDSTYLE</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 44</c>): sets the extended styles that <c>wParam</c>, a
    /// mask, names to what they are in <c>lParam</c>.
    /// </summary>
    public const int SetExtendedStyle = 0x112C;

    /// <summary>
    /// <c>TVS_EX_PARTIALCHECKBOXES</c> (<c>CommCtrl.h</c>): an extended style, a check box before each item that can be partly
    /// checked. The tree takes it only while it has no item.
    /// </summary>
    public const int PartialCheckBoxes = 0x0080;

    /// <summary>
    /// <c>TVM_HITTEST</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 17</c>): says what is at a point, in the
    /// <c>TVHITTESTINFO</c> (<see cref="Ui.TreeHitTest"/>) in <c>lParam</c>.
    /// </summary>
    public const int HitTest = 0x1111;

    /// <summary><c>TVHT_ONITEMSTATEICON</c> (<c>CommCtrl.h</c>): the point is on an item's state image, its check box here.</summary>
    public const uint OnItemStateIcon = 0x0040;

    /// <summary>
    /// <c>TVM_SETIMAGELIST</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 9</c>): gives the tree the image list in <c>lParam</c>, 0 for
    /// none, for the use in <c>wParam</c>, such as <see cref="StateImages"/>; answers with the one it had.
    /// </summary>
    public const int SetImageList = 0x1109;

    /// <summary><c>TVM_GETIMAGELIST</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 8</c>): the image list for the use in <c>wParam</c>, or 0.</summary>
    public const int GetImageList = 0x1108;

    /// <summary><c>TVSIL_STATE</c> (<c>CommCtrl.h</c>): the image list of the items' states, which the check boxes are in.</summary>
    public const int StateImages = 2;

    /// <summary><c>TVGN_CARET</c> (<c>CommCtrl.h</c>): the selected item; with <see cref="SelectItem"/>, selects one.</summary>
    public const int Caret = 0x0009;
}
