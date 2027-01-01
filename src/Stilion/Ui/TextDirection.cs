using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Ui;

/// <summary>
/// Keeps what holds code, paths, patterns or shortcuts left to right in a window laid out right to left, as
/// in Hebrew (<see cref="Utils.InterfaceLanguages.Apply(String)"/>). In a window laid out left to right it does
/// nothing more than ask for the direction.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal static class TextDirection {
    /// <summary>
    /// The field <paramref name="create"/> makes in <paramref name="parent"/>, left to right whatever the
    /// parent's direction.
    /// </summary>
    /// <remarks>
    /// An edit control takes its direction and its alignment from its parent as it's made. Changed afterwards,
    /// the text stays at the right edge, and RichEdit doesn't change at all, though wxWidgets says it did; so
    /// the parent is left to right for as long as it takes to make the field.
    /// </remarks>
    public static TextCtrl MakeLeftToRight(Window parent, Func<TextCtrl> create) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(create);

        if (parent.LayoutDirection != LayoutDirection.RightToLeft) {
            return create();
        }

        parent.LayoutDirection = LayoutDirection.LeftToRight;
        try {
            return create();
        } finally {
            parent.LayoutDirection = LayoutDirection.RightToLeft;
        }
    }

    /// <summary>
    /// Has a control that lists names, such as the explorer's tree, the tabs or a list of languages, read each of
    /// them left to right in a window laid out right to left, so <c>.gitignore</c> and <c>C#</c> show as they are.
    /// The control itself stays mirrored, its text at the right edge. It adds nothing to the text, so what is
    /// typed to find an item, and what a screen reader says, are the names alone.
    /// </summary>
    /// <remarks>
    /// In a mirrored window <c>WS_EX_RTLREADING</c>, and the tree's own <c>TVS_RTLREADING</c>, stand for the
    /// direction opposite to the window's: left to right. The title bar and the status bar don't follow it, and
    /// their names have marks instead (<see cref="Utils.RightToLeftText"/>).
    /// </remarks>
    public static void ReadLeftToRight(Window control) {
        ArgumentNullException.ThrowIfNull(control);

        if (control.LayoutDirection != LayoutDirection.RightToLeft) {
            return;
        }

        var (index, bit) = control is TreeCtrl
            ? (NativeWindowStyle.GwlStyle, TreeView.RtlReading)
            : (NativeWindowStyle.GwlExStyle, NativeWindowStyle.WsExRtlReading);
        var style = InteropMethods.GetWindowLongPtr(control.NativeHandle, index);
        InteropMethods.SetWindowLongPtr(control.NativeHandle, index, style | bit);
    }

    /// <summary>
    /// Has <paramref name="field"/>, the edit control a tree made over an item's label, read left to right. Its
    /// text stays at the edge the label is at.
    /// </summary>
    public static void ReadLeftToRight(nint field) {
        var style = InteropMethods.GetWindowLongPtr(field, NativeWindowStyle.GwlExStyle);
        if ((style & NativeWindowStyle.WsExRtlReading) != 0) {
            InteropMethods.SetWindowLongPtr(field, NativeWindowStyle.GwlExStyle, style & ~NativeWindowStyle.WsExRtlReading);
        }
    }
}
