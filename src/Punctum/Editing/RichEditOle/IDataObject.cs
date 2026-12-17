using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Editing.RichEditOle;

/// <summary>
/// OLE's <c>IDataObject</c> (<c>objidl.h</c>): data on the clipboard or dragged, in the formats it
/// offers. The callback asks a pasted or dropped one which formats it holds
/// (<see cref="QueryGetData"/>).
/// </summary>
/// <remarks>
/// The source generator builds the vtable in declaration order, so every method of
/// <c>objidl.h</c> is here in its exact place: the one Punctum calls is typed, every other one is a
/// placeholder named <c>Unused…</c> after the slot it holds, and is never called. The comment on
/// each slot is its vtable index, counting <c>IUnknown</c>'s three.
/// </remarks>
[GeneratedComInterface]
[Guid(DataTransfer.IidDataObject)]
internal partial interface IDataObject {
    /// <summary>Slot 3, <c>GetData</c>.</summary>
    void UnusedGetData();

    /// <summary>Slot 4, <c>GetDataHere</c>.</summary>
    void UnusedGetDataHere();

    /// <summary>
    /// Slot 5, <c>QueryGetData</c>: <c>S_OK</c> when the data object holds data in
    /// <paramref name="format"/>, <c>S_FALSE</c> or a failure when it doesn't.
    /// </summary>
    [PreserveSig]
    int QueryGetData(in FormatEtc format);

    /// <summary>Slot 6, <c>GetCanonicalFormatEtc</c>.</summary>
    void UnusedGetCanonicalFormatEtc();

    /// <summary>Slot 7, <c>SetData</c>.</summary>
    void UnusedSetData();

    /// <summary>Slot 8, <c>EnumFormatEtc</c>.</summary>
    void UnusedEnumFormatEtc();

    /// <summary>Slot 9, <c>DAdvise</c>.</summary>
    void UnusedDAdvise();

    /// <summary>Slot 10, <c>DUnadvise</c>.</summary>
    void UnusedDUnadvise();

    /// <summary>Slot 11, <c>EnumDAdvise</c>.</summary>
    void UnusedEnumDAdvise();
}
