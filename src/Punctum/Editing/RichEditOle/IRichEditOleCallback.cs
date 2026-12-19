using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Editing.RichEditOle;

/// <summary>
/// RichEdit's <c>IRichEditOleCallback</c> (<c>richole.h</c>): what the control asks its client for
/// as it pastes, takes a drop, starts a drag or opens a context menu, given to it with
/// <see cref="RichEdit.EmSetOleCallback"/>.
/// </summary>
/// <remarks>
/// Implemented by Punctum (<see cref="RichEditOleCallback"/>), not called: every method of the
/// header is here in its exact place, since the source generator builds the vtable in declaration
/// order, each with its vtable slot, counting <c>IUnknown</c>'s three. Pointers to OLE objects,
/// storages, frames and data objects come as raw pointers, which the callback doesn't keep. Each
/// method returns an <c>HRESULT</c>.
/// </remarks>
[GeneratedComInterface]
[Guid(RichEdit.IidRichEditOleCallback)]
internal partial interface IRichEditOleCallback {
    /// <summary>
    /// Slot 3, <c>GetNewStorage</c>: a storage for an OLE object pasted or dropped in, written to
    /// <paramref name="storage"/>.
    /// </summary>
    [PreserveSig]
    int GetNewStorage(nint storage);

    /// <summary>Slot 4, <c>GetInPlaceContext</c>: the windows an OLE object activated in place lives in.</summary>
    [PreserveSig]
    int GetInPlaceContext(nint frame, nint document, nint frameInfo);

    /// <summary>Slot 5, <c>ShowContainerUI</c>: whether to show the container's menus and tool bars.</summary>
    [PreserveSig]
    int ShowContainerUI(int show);

    /// <summary>Slot 6, <c>QueryInsertObject</c>: whether an OLE object may go in at the position <paramref name="position"/>.</summary>
    [PreserveSig]
    int QueryInsertObject(nint classId, nint storage, int position);

    /// <summary>Slot 7, <c>DeleteObject</c>: an OLE object is about to be deleted.</summary>
    [PreserveSig]
    int DeleteObject(nint oleObject);

    /// <summary>
    /// Slot 8, <c>QueryAcceptData</c>: whether to take the data object <paramref name="dataObject"/>
    /// pasted (<paramref name="operation"/> <see cref="RichEdit.RecoPaste"/>) or dropped
    /// (<see cref="RichEdit.RecoDrop"/>), and in which clipboard format, written to
    /// <paramref name="format"/>: 0 there lets the control take the richest it knows. A failure
    /// refuses the data; <c>S_OK</c> lets the control import it, in the format given.
    /// <paramref name="isReally"/> is 0 when the control only asks, as it does while a drag passes
    /// over it and for <c>EM_CANPASTE</c>.
    /// </summary>
    [PreserveSig]
    int QueryAcceptData(nint dataObject, ref ushort format, int operation, int isReally, nint metafilePicture);

    /// <summary>Slot 9, <c>ContextSensitiveHelp</c>: whether to enter context-sensitive help mode.</summary>
    [PreserveSig]
    int ContextSensitiveHelp(int enterMode);

    /// <summary>
    /// Slot 10, <c>GetClipboardData</c>: a data object of the client's own for a copy, a cut or a
    /// drag of the range at <paramref name="range"/>; <c>E_NOTIMPL</c> lets the control make its own.
    /// </summary>
    [PreserveSig]
    int GetClipboardData(nint range, int operation, nint dataObject);

    /// <summary>
    /// Slot 11, <c>GetDragDropEffect</c>: the effect a drag allows, or a drop over the control takes,
    /// at <paramref name="effect"/>, which holds the control's own choice.
    /// </summary>
    [PreserveSig]
    int GetDragDropEffect(int isDrag, int keyState, nint effect);

    /// <summary>
    /// Slot 12, <c>GetContextMenu</c>: the menu the control shows for a right click or the keyboard's
    /// context menu key, written to <paramref name="menu"/>, which the control destroys once it's shown.
    /// </summary>
    [PreserveSig]
    int GetContextMenu(ushort selectionType, nint oleObject, nint range, nint menu);
}
