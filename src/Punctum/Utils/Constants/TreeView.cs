namespace Oire.Punctum.Utils.Constants;

/// <summary>The tree view control's messages Punctum sends (<c>CommCtrl.h</c>).</summary>
internal static class TreeView {
    /// <summary>
    /// <c>TVM_GETEDITCONTROL</c> (<c>CommCtrl.h</c>, <c>TV_FIRST + 15</c>): the field a label is being
    /// edited in, which is there already when <c>TVN_BEGINLABELEDIT</c> is sent, or 0.
    /// </summary>
    public const int GetEditControl = 0x110F;
}
