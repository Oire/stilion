using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using TomConstants = Oire.Punctum.Utils.Constants.Tom;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// TOM's <c>ITextRange</c> (<c>tom.h</c>): a stretch of a RichEdit document.
/// </summary>
/// <remarks>
/// Declared as <see cref="ITextDocument"/> is: every slot of <c>tom.h</c> up to the last one
/// called, in its exact place, the ones not called as <c>Unused…</c> placeholders. The comment on
/// each slot is its vtable index, counting <c>IUnknown</c>'s three. Slots after
/// <see cref="SetRange"/> are left out: nothing after the last declared slot is ever called.
/// </remarks>
[GeneratedComInterface]
[Guid(TomConstants.IidTextRange)]
internal partial interface ITextRange {
    /// <summary>Slot 3, <c>IDispatch::GetTypeInfoCount</c>.</summary>
    void UnusedGetTypeInfoCount();

    /// <summary>Slot 4, <c>IDispatch::GetTypeInfo</c>.</summary>
    void UnusedGetTypeInfo();

    /// <summary>Slot 5, <c>IDispatch::GetIDsOfNames</c>.</summary>
    void UnusedGetIDsOfNames();

    /// <summary>Slot 6, <c>IDispatch::Invoke</c>.</summary>
    void UnusedInvoke();

    /// <summary>Slot 7, <c>GetText</c>.</summary>
    void UnusedGetText();

    /// <summary>Slot 8, <c>SetText</c>.</summary>
    void UnusedSetText();

    /// <summary>Slot 9, <c>GetChar</c>.</summary>
    void UnusedGetChar();

    /// <summary>Slot 10, <c>SetChar</c>.</summary>
    void UnusedSetChar();

    /// <summary>Slot 11, <c>GetDuplicate</c>.</summary>
    void UnusedGetDuplicate();

    /// <summary>Slot 12, <c>GetFormattedText</c>.</summary>
    void UnusedGetFormattedText();

    /// <summary>Slot 13, <c>SetFormattedText</c>.</summary>
    void UnusedSetFormattedText();

    /// <summary>Slot 14, <c>GetStart</c>.</summary>
    void UnusedGetStart();

    /// <summary>Slot 15, <c>SetStart</c>.</summary>
    void UnusedSetStart();

    /// <summary>Slot 16, <c>GetEnd</c>.</summary>
    void UnusedGetEnd();

    /// <summary>Slot 17, <c>SetEnd</c>.</summary>
    void UnusedSetEnd();

    /// <summary>
    /// Slot 18, <c>GetFont</c>: the range's character format. It's live: setting a property on it
    /// formats the text the range covers.
    /// </summary>
    /// <remarks>Each call gets a wrapper of its own, as <see cref="ITextDocument.Range"/>'s does.</remarks>
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<ITextFont>))]
    ITextFont GetFont();

    /// <summary>Slot 19, <c>SetFont</c>.</summary>
    void UnusedSetFont();

    /// <summary>Slot 20, <c>GetPara</c>.</summary>
    void UnusedGetPara();

    /// <summary>Slot 21, <c>SetPara</c>.</summary>
    void UnusedSetPara();

    /// <summary>Slot 22, <c>GetStoryLength</c>.</summary>
    void UnusedGetStoryLength();

    /// <summary>Slot 23, <c>GetStoryType</c>.</summary>
    void UnusedGetStoryType();

    /// <summary>Slot 24, <c>Collapse</c>.</summary>
    void UnusedCollapse();

    /// <summary>Slot 25, <c>Expand</c>.</summary>
    void UnusedExpand();

    /// <summary>Slot 26, <c>GetIndex</c>.</summary>
    void UnusedGetIndex();

    /// <summary>Slot 27, <c>SetIndex</c>.</summary>
    void UnusedSetIndex();

    /// <summary>
    /// Slot 28, <c>SetRange</c>: moves the range to cover <paramref name="cpAnchor"/> to
    /// <paramref name="cpActive"/>, in either order, clamped to the story.
    /// </summary>
    void SetRange(int cpAnchor, int cpActive);
}
