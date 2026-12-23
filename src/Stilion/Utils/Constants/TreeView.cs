namespace Oire.Stilion.Utils.Constants;

/// <summary>The tree view control's messages Stilion sends (<c>CommCtrl.h</c>).</summary>
internal static class TreeView {
    /// <summary>
    /// <c>TVM_GETEDITCONTROL</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 15</c>): the field a label is being
    /// edited in, which is there already when <c>TVN_BEGINLABELEDIT</c> is sent, or 0.
    /// </summary>
    public const int GetEditControl = 0x110F;

    /// <summary>
    /// <c>TVS_RTLREADING</c> (<c>CommCtrl.h</c>): a tree's style, its text read the other way than its parent's.
    /// </summary>
    public const int RtlReading = 0x0040;
}
