using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Oire.Punctum.Tests.Editing;

/// <summary>
/// OLE's <c>IDropTarget</c> (<c>oleidl.h</c>), a window's drop target as <c>RegisterDragDrop</c>
/// registered it: the tests drop a data object on the editor through it, as a drag ending over the
/// editor does.
/// </summary>
/// <remarks>
/// The source generator builds the vtable in declaration order, so every method of <c>oleidl.h</c>
/// is here in its exact place; the comment on each is its vtable slot, counting <c>IUnknown</c>'s
/// three. A point is a <c>POINTL</c> in screen coordinates, passed by value: x in the low 32 bits of
/// a 64-bit value, y in the high.
/// </remarks>
[GeneratedComInterface]
[Guid(Iid)]
internal partial interface IDropTarget {
    /// <summary><c>IID_IDropTarget</c> (<c>oleidl.h</c>).</summary>
    public const string Iid = "00000122-0000-0000-C000-000000000046";

    /// <summary>Slot 3, <c>DragEnter</c>: a drag carrying <paramref name="dataObject"/> came over the window.</summary>
    [PreserveSig]
    int DragEnter(nint dataObject, int keyState, long point, ref int effect);

    /// <summary>Slot 4, <c>DragOver</c>: the drag moved over the window.</summary>
    [PreserveSig]
    int DragOver(int keyState, long point, ref int effect);

    /// <summary>Slot 5, <c>DragLeave</c>: the drag left the window, or was canceled.</summary>
    [PreserveSig]
    int DragLeave();

    /// <summary>Slot 6, <c>Drop</c>: the drag ended over the window, dropping <paramref name="dataObject"/>.</summary>
    [PreserveSig]
    int Drop(nint dataObject, int keyState, long point, ref int effect);
}
