using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using TomConstants = Oire.Punctum.Utils.Constants.Tom;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// TOM's <c>ITextFont</c> (<c>tom.h</c>): the character format of a range.
/// </summary>
/// <remarks>
/// Declared as <see cref="ITextDocument"/> is: every slot of <c>tom.h</c> up to the last one
/// called, in its exact place, the ones not called as <c>Unused…</c> placeholders. The comment on
/// each slot is its vtable index, counting <c>IUnknown</c>'s three. Slots after
/// <see cref="SetForeColor"/> are left out: nothing after the last declared slot is ever called.
/// </remarks>
[GeneratedComInterface]
[Guid(TomConstants.IidTextFont)]
internal partial interface ITextFont {
    /// <summary>Slot 3, <c>IDispatch::GetTypeInfoCount</c>.</summary>
    void UnusedGetTypeInfoCount();

    /// <summary>Slot 4, <c>IDispatch::GetTypeInfo</c>.</summary>
    void UnusedGetTypeInfo();

    /// <summary>Slot 5, <c>IDispatch::GetIDsOfNames</c>.</summary>
    void UnusedGetIDsOfNames();

    /// <summary>Slot 6, <c>IDispatch::Invoke</c>.</summary>
    void UnusedInvoke();

    /// <summary>Slot 7, <c>GetDuplicate</c>.</summary>
    void UnusedGetDuplicate();

    /// <summary>Slot 8, <c>SetDuplicate</c>.</summary>
    void UnusedSetDuplicate();

    /// <summary>Slot 9, <c>CanChange</c>.</summary>
    void UnusedCanChange();

    /// <summary>Slot 10, <c>IsEqual</c>.</summary>
    void UnusedIsEqual();

    /// <summary>Slot 11, <c>Reset</c>.</summary>
    void UnusedReset();

    /// <summary>Slot 12, <c>GetStyle</c>.</summary>
    void UnusedGetStyle();

    /// <summary>Slot 13, <c>SetStyle</c>.</summary>
    void UnusedSetStyle();

    /// <summary>Slot 14, <c>GetAllCaps</c>.</summary>
    void UnusedGetAllCaps();

    /// <summary>Slot 15, <c>SetAllCaps</c>.</summary>
    void UnusedSetAllCaps();

    /// <summary>Slot 16, <c>GetAnimation</c>.</summary>
    void UnusedGetAnimation();

    /// <summary>Slot 17, <c>SetAnimation</c>.</summary>
    void UnusedSetAnimation();

    /// <summary>Slot 18, <c>GetBackColor</c>.</summary>
    void UnusedGetBackColor();

    /// <summary>Slot 19, <c>SetBackColor</c>.</summary>
    void UnusedSetBackColor();

    /// <summary>Slot 20, <c>GetBold</c>.</summary>
    void UnusedGetBold();

    /// <summary>Slot 21, <c>SetBold</c>.</summary>
    void UnusedSetBold();

    /// <summary>Slot 22, <c>GetEmboss</c>.</summary>
    void UnusedGetEmboss();

    /// <summary>Slot 23, <c>SetEmboss</c>.</summary>
    void UnusedSetEmboss();

    /// <summary>Slot 24, <c>GetForeColor</c> (the <c>ForeColor</c> property's getter).</summary>
    /// <returns>The text color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>), or a <c>tom…</c> value.</returns>
    int GetForeColor();

    /// <summary>Slot 25, <c>SetForeColor</c> (the <c>ForeColor</c> property's setter).</summary>
    /// <param name="value">The text color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>).</param>
    void SetForeColor(int value);
}
