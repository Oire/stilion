using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using TomConstants = Oire.Punctum.Utils.Constants.Tom;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// TOM's <c>ITextDocument</c> (<c>tom.h</c>): a RichEdit control's document.
/// </summary>
/// <remarks>
/// The source generator builds the vtable in declaration order, so every method of <c>tom.h</c> is
/// here in its exact place: the ones Punctum calls are typed, every other one is a placeholder
/// named <c>Unused…</c> after the slot it holds, and is never called. <c>ITextDocument</c> derives
/// from <c>IDispatch</c>, which the generator doesn't model, so its four methods come first.
/// <c>tom.h</c>'s <c>long</c> is <see cref="Int32"/>. The comment on each slot is its vtable index,
/// counting <c>IUnknown</c>'s three.
/// </remarks>
[GeneratedComInterface]
[Guid(TomConstants.IidTextDocument)]
internal partial interface ITextDocument {
    /// <summary>Slot 3, <c>IDispatch::GetTypeInfoCount</c>.</summary>
    void UnusedGetTypeInfoCount();

    /// <summary>Slot 4, <c>IDispatch::GetTypeInfo</c>.</summary>
    void UnusedGetTypeInfo();

    /// <summary>Slot 5, <c>IDispatch::GetIDsOfNames</c>.</summary>
    void UnusedGetIDsOfNames();

    /// <summary>Slot 6, <c>IDispatch::Invoke</c>.</summary>
    void UnusedInvoke();

    /// <summary>Slot 7, <c>GetName</c>.</summary>
    void UnusedGetName();

    /// <summary>Slot 8, <c>GetSelection</c>.</summary>
    void UnusedGetSelection();

    /// <summary>Slot 9, <c>GetStoryCount</c>.</summary>
    void UnusedGetStoryCount();

    /// <summary>Slot 10, <c>GetStoryRanges</c>.</summary>
    void UnusedGetStoryRanges();

    /// <summary>Slot 11, <c>GetSaved</c>.</summary>
    void UnusedGetSaved();

    /// <summary>Slot 12, <c>SetSaved</c>.</summary>
    void UnusedSetSaved();

    /// <summary>Slot 13, <c>GetDefaultTabStop</c>.</summary>
    void UnusedGetDefaultTabStop();

    /// <summary>Slot 14, <c>SetDefaultTabStop</c>.</summary>
    void UnusedSetDefaultTabStop();

    /// <summary>Slot 15, <c>New</c>.</summary>
    void UnusedNew();

    /// <summary>Slot 16, <c>Open</c>.</summary>
    void UnusedOpen();

    /// <summary>Slot 17, <c>Save</c>.</summary>
    void UnusedSave();

    /// <summary>
    /// Slot 18, <c>Freeze</c>: stops the control from redrawing until as many <see cref="Unfreeze"/>
    /// calls as <c>Freeze</c> calls.
    /// </summary>
    /// <returns>The freeze count after this call.</returns>
    int Freeze();

    /// <summary>Slot 19, <c>Unfreeze</c>: undoes one <see cref="Freeze"/>; the control redraws at 0.</summary>
    /// <returns>The freeze count after this call.</returns>
    int Unfreeze();

    /// <summary>Slot 20, <c>BeginEditCollection</c>.</summary>
    void UnusedBeginEditCollection();

    /// <summary>Slot 21, <c>EndEditCollection</c>.</summary>
    void UnusedEndEditCollection();

    /// <summary>
    /// Slot 22, <c>Undo</c>: undoes <paramref name="count"/> operations, or, given
    /// <see cref="TomConstants.Suspend"/> or <see cref="TomConstants.Resume"/>, suspends or resumes
    /// undo collection.
    /// </summary>
    /// <returns>How many operations were undone.</returns>
    int Undo(int count);

    /// <summary>Slot 23, <c>Redo</c>.</summary>
    void UnusedRedo();

    /// <summary>
    /// Slot 24, <c>Range</c>: a new range over the story, from <paramref name="cpActive"/> to
    /// <paramref name="cpAnchor"/> in either order, clamped to the story.
    /// </summary>
    /// <remarks>
    /// Every call gets a new wrapper of its own (<see cref="UniqueComInterfaceMarshaller{T}"/>),
    /// so releasing it at once with <see cref="ComObject.FinalRelease"/> never touches another
    /// caller's wrapper, even when a new range reuses a released one's address.
    /// </remarks>
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<ITextRange>))]
    ITextRange Range(int cpActive, int cpAnchor);

    /// <summary>Slot 25, <c>RangeFromPoint</c>.</summary>
    void UnusedRangeFromPoint();
}
