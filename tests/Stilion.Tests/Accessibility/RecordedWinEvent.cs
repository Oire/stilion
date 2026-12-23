using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>A WinEvent <see cref="WinEventRecorder"/> recorded.</summary>
/// <param name="EventType">The event, such as <c>EVENT_OBJECT_VALUECHANGE</c>.</param>
/// <param name="ObjectId">The object within the window, such as <c>OBJID_CLIENT</c> or <c>OBJID_CARET</c>.</param>
/// <param name="ChildId">The child of that object, or <c>CHILDID_SELF</c>.</param>
internal sealed record RecordedWinEvent(uint EventType, int ObjectId, int ChildId) {
    /// <summary>
    /// Whether a screen reader acts on this event for an edit control: a value or a name change, a
    /// selection or text-selection change, the caret moving, or the content scrolling.
    /// </summary>
    public bool IsAnnounced => EventType switch {
        WinEvent.ObjectValueChange
            or WinEvent.ObjectNameChange
            or WinEvent.ObjectSelection
            or WinEvent.ObjectTextSelectionChanged
            or WinEvent.ObjectContentScrolled => true,
        WinEvent.ObjectLocationChange => ObjectId == Oire.Stilion.Utils.Constants.ObjectId.Caret,
        _ => false,
    };

    /// <summary>
    /// The event by its <c>WinUser.h</c> name where it's one of those named in
    /// <see cref="WinEvent"/>, for messages.
    /// </summary>
    public override string ToString() {
        var name = EventType switch {
            WinEvent.ObjectValueChange => "EVENT_OBJECT_VALUECHANGE",
            WinEvent.ObjectNameChange => "EVENT_OBJECT_NAMECHANGE",
            WinEvent.ObjectFocus => "EVENT_OBJECT_FOCUS",
            WinEvent.ObjectSelection => "EVENT_OBJECT_SELECTION",
            WinEvent.ObjectTextSelectionChanged => "EVENT_OBJECT_TEXTSELECTIONCHANGED",
            WinEvent.ObjectContentScrolled => "EVENT_OBJECT_CONTENTSCROLLED",
            WinEvent.ObjectLocationChange => "EVENT_OBJECT_LOCATIONCHANGE",
            _ => $"0x{EventType:X4}",
        };
        return $"{name} (object {ObjectId}, child {ChildId})";
    }
}
