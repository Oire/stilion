using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Editing.Oleacc;

/// <summary>
/// MSAA's <c>IAccPropServices</c> (<c>oleacc.h</c>): Dynamic Annotation, which gives a window's MSAA
/// object a property, such as its name, in place of the one the object reports, while the object
/// itself, its role and its text stay the control's own.
/// </summary>
/// <remarks>
/// The source generator builds the vtable in declaration order, so every method of
/// <c>oleacc.h</c> is here in its exact place: the ones Stilion calls are typed, every other one is
/// a placeholder named <c>Unused…</c> after the slot it holds, and is never called. The comment on
/// each slot is its vtable index, counting <c>IUnknown</c>'s three. A <c>DWORD</c> object or child ID
/// is an <see cref="Int32"/> here, as <see cref="ObjectId"/> holds them; an <c>MSAAPROPID</c> is a
/// <see cref="Guid"/>, passed by value. Every method returns its <c>HRESULT</c>.
/// </remarks>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid(ActiveAccessibility.IidAccPropServices)]
internal partial interface IAccPropServices {
    /// <summary>Slot 3, <c>SetPropValue</c>.</summary>
    void UnusedSetPropValue();

    /// <summary>Slot 4, <c>SetPropServer</c>.</summary>
    void UnusedSetPropServer();

    /// <summary>Slot 5, <c>ClearProps</c>.</summary>
    void UnusedClearProps();

    /// <summary>Slot 6, <c>SetHwndProp</c>.</summary>
    void UnusedSetHwndProp();

    /// <summary>
    /// Slot 7, <c>SetHwndPropStr</c>: gives the object <paramref name="objectId"/>, child
    /// <paramref name="childId"/>, of the window <paramref name="window"/> the string property
    /// <paramref name="property"/>.
    /// </summary>
    [PreserveSig]
    int SetHwndPropStr(nint window, int objectId, int childId, Guid property, string value);

    /// <summary>Slot 8, <c>SetHwndPropServer</c>.</summary>
    void UnusedSetHwndPropServer();

    /// <summary>
    /// Slot 9, <c>ClearHwndProps</c>: takes away the <paramref name="count"/> properties from
    /// <paramref name="properties"/> on, which <see cref="SetHwndPropStr"/> gave the object.
    /// </summary>
    [PreserveSig]
    int ClearHwndProps(nint window, int objectId, int childId, in Guid properties, int count);

    /// <summary>Slot 10, <c>ComposeHwndIdentityString</c>.</summary>
    void UnusedComposeHwndIdentityString();

    /// <summary>Slot 11, <c>DecomposeHwndIdentityString</c>.</summary>
    void UnusedDecomposeHwndIdentityString();

    /// <summary>Slot 12, <c>SetHmenuProp</c>.</summary>
    void UnusedSetHmenuProp();

    /// <summary>Slot 13, <c>SetHmenuPropStr</c>.</summary>
    void UnusedSetHmenuPropStr();

    /// <summary>Slot 14, <c>SetHmenuPropServer</c>.</summary>
    void UnusedSetHmenuPropServer();

    /// <summary>Slot 15, <c>ClearHmenuProps</c>.</summary>
    void UnusedClearHmenuProps();

    /// <summary>Slot 16, <c>ComposeHmenuIdentityString</c>.</summary>
    void UnusedComposeHmenuIdentityString();

    /// <summary>Slot 17, <c>DecomposeHmenuIdentityString</c>.</summary>
    void UnusedDecomposeHmenuIdentityString();
}
