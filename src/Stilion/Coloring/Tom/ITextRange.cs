using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Coloring.Tom;

/// <summary>
/// TOM's <c>ITextRange</c> (<c>tom.h</c>): a stretch of a RichEdit document, for replacing text
/// without moving the selection (<see cref="TomDocument.Replace"/>).
/// </summary>
/// <remarks>
/// Declared as <see cref="ITextDocument"/> is: every method of <c>tom.h</c> in its exact place, the
/// ones Stilion calls typed and every other one a placeholder named <c>Unused…</c>, never called;
/// <c>IDispatch</c>'s four first. The comment on each slot is its vtable index, counting
/// <c>IUnknown</c>'s three.
/// </remarks>
[GeneratedComInterface]
[Guid(TextObjectModel.IidTextRange)]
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

    /// <summary>
    /// Slot 8, <c>SetText</c>: replaces the range's text with <paramref name="text"/>, as one
    /// undoable edit. The selection stays where it was, moved along by what the edit took away or
    /// added before it.
    /// </summary>
    void SetText([MarshalUsing(typeof(BStrStringMarshaller))] string text);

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

    /// <summary>Slot 18, <c>GetFont</c>.</summary>
    void UnusedGetFont();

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

    /// <summary>Slot 28, <c>SetRange</c>.</summary>
    void UnusedSetRange();

    /// <summary>Slot 29, <c>InRange</c>.</summary>
    void UnusedInRange();

    /// <summary>Slot 30, <c>InStory</c>.</summary>
    void UnusedInStory();

    /// <summary>Slot 31, <c>IsEqual</c>.</summary>
    void UnusedIsEqual();

    /// <summary>Slot 32, <c>Select</c>.</summary>
    void UnusedSelect();

    /// <summary>Slot 33, <c>StartOf</c>.</summary>
    void UnusedStartOf();

    /// <summary>Slot 34, <c>EndOf</c>.</summary>
    void UnusedEndOf();

    /// <summary>Slot 35, <c>Move</c>.</summary>
    void UnusedMove();

    /// <summary>Slot 36, <c>MoveStart</c>.</summary>
    void UnusedMoveStart();

    /// <summary>Slot 37, <c>MoveEnd</c>.</summary>
    void UnusedMoveEnd();

    /// <summary>Slot 38, <c>MoveWhile</c>.</summary>
    void UnusedMoveWhile();

    /// <summary>Slot 39, <c>MoveStartWhile</c>.</summary>
    void UnusedMoveStartWhile();

    /// <summary>Slot 40, <c>MoveEndWhile</c>.</summary>
    void UnusedMoveEndWhile();

    /// <summary>Slot 41, <c>MoveUntil</c>.</summary>
    void UnusedMoveUntil();

    /// <summary>Slot 42, <c>MoveStartUntil</c>.</summary>
    void UnusedMoveStartUntil();

    /// <summary>Slot 43, <c>MoveEndUntil</c>.</summary>
    void UnusedMoveEndUntil();

    /// <summary>Slot 44, <c>FindText</c>.</summary>
    void UnusedFindText();

    /// <summary>Slot 45, <c>FindTextStart</c>.</summary>
    void UnusedFindTextStart();

    /// <summary>Slot 46, <c>FindTextEnd</c>.</summary>
    void UnusedFindTextEnd();

    /// <summary>Slot 47, <c>Delete</c>.</summary>
    void UnusedDelete();

    /// <summary>Slot 48, <c>Cut</c>.</summary>
    void UnusedCut();

    /// <summary>Slot 49, <c>Copy</c>.</summary>
    void UnusedCopy();

    /// <summary>Slot 50, <c>Paste</c>.</summary>
    void UnusedPaste();

    /// <summary>Slot 51, <c>CanPaste</c>.</summary>
    void UnusedCanPaste();

    /// <summary>Slot 52, <c>CanEdit</c>.</summary>
    void UnusedCanEdit();

    /// <summary>Slot 53, <c>ChangeCase</c>.</summary>
    void UnusedChangeCase();

    /// <summary>Slot 54, <c>GetPoint</c>.</summary>
    void UnusedGetPoint();

    /// <summary>Slot 55, <c>SetPoint</c>.</summary>
    void UnusedSetPoint();

    /// <summary>Slot 56, <c>ScrollIntoView</c>.</summary>
    void UnusedScrollIntoView();

    /// <summary>Slot 57, <c>GetEmbeddedObject</c>.</summary>
    void UnusedGetEmbeddedObject();
}
