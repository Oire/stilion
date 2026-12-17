namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The OLE data transfer values, from <c>objidl.h</c> and <c>wtypes.h</c>, that the editor's
/// <c>IRichEditOleCallback</c> asks a pasted or dropped data object with.
/// </summary>
internal static class DataTransfer {
    /// <summary><c>IID_IDataObject</c> (<c>objidl.h</c>).</summary>
    public const string IidDataObject = "0000010E-0000-0000-C000-000000000046";

    /// <summary><c>DVASPECT_CONTENT</c> (<c>wtypes.h</c>): the data itself, not an icon or a thumbnail of it.</summary>
    public const int DvAspectContent = 1;

    /// <summary><c>TYMED_HGLOBAL</c> (<c>objidl.h</c>): data in global memory, as text on the clipboard is.</summary>
    public const int TymedHGlobal = 1;
}
