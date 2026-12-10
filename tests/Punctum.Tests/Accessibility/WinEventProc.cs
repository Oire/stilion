namespace Oire.Punctum.Tests.Accessibility;

/// <summary>
/// <c>WINEVENTPROC</c> (<c>WinUser.h</c>): what <c>SetWinEventHook</c> calls for each event.
/// </summary>
/// <param name="hook">The hook the event came through.</param>
/// <param name="eventType">The event, such as <c>EVENT_OBJECT_VALUECHANGE</c>.</param>
/// <param name="window">The window the event is about.</param>
/// <param name="objectId">The object within the window, such as <c>OBJID_CLIENT</c> or <c>OBJID_CARET</c>.</param>
/// <param name="childId">The child of that object, or <c>CHILDID_SELF</c>.</param>
/// <param name="threadId">The thread that raised the event.</param>
/// <param name="time">When the event was raised, in milliseconds.</param>
internal delegate void WinEventProc(
    nint hook,
    uint eventType,
    nint window,
    int objectId,
    int childId,
    uint threadId,
    uint time
);
