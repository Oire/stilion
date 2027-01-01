namespace Oire.Stilion.Utils.Constants;

/// <summary>The tree view control's messages Stilion sends (<c>CommCtrl.h</c>).</summary>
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
}
