using System.Diagnostics;
using System.Windows.Automation;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Records the UI Automation events a screen reader acts on for an edit control: text changes,
/// text selection changes, and changes of its value. These come from the control's own UI
/// Automation provider, which a WinEvent hook doesn't see.
/// </summary>
/// <remarks>
/// Create it and dispose of it on a thread other than the GUI thread, while the GUI thread runs
/// its message loop: a UI Automation client in the provider's own process calls into the GUI
/// thread, and doing that from the GUI thread itself deadlocks. UI Automation delivers the events
/// on threads of its own, asynchronously, so the record is locked.
/// </remarks>
internal sealed class UiaEventRecorder: IDisposable {
    private const string TextChanged = "TextPattern.TextChangedEvent";
    private const string TextSelectionChanged = "TextPattern.TextSelectionChangedEvent";
    private const string ValueChanged = "ValuePattern.ValueProperty changed";

    private readonly AutomationElement element;
    private readonly AutomationEventHandler onEvent;
    private readonly AutomationPropertyChangedEventHandler onPropertyChanged;
    private readonly List<RecordedUiaEvent> events = [];
    private bool disposed;

    /// <summary>Starts recording the events for the control <paramref name="window"/>.</summary>
    /// <param name="window">The control's window handle, its <see cref="Window.NativeHandle"/>.</param>
    /// <exception cref="InvalidOperationException">On the GUI thread.</exception>
    public UiaEventRecorder(nint window) {
        if (Application.IsGuiThread) {
            throw new InvalidOperationException(
                "A UI Automation recorder on the GUI thread would deadlock; create it on the test thread."
            );
        }

        element = AutomationElement.FromHandle(window);
        onEvent = (_, e) => Record(e.EventId == TextPattern.TextChangedEvent ? TextChanged : TextSelectionChanged);
        onPropertyChanged = (_, _) => Record(ValueChanged);

        Automation.AddAutomationEventHandler(TextPattern.TextChangedEvent, element, TreeScope.Element, onEvent);
        Automation.AddAutomationEventHandler(
            TextPattern.TextSelectionChangedEvent,
            element,
            TreeScope.Element,
            onEvent
        );
        Automation.AddAutomationPropertyChangedEventHandler(
            element,
            TreeScope.Element,
            onPropertyChanged,
            ValuePattern.ValueProperty
        );
    }

    /// <summary>Every event recorded so far, in the order they arrived.</summary>
    public IReadOnlyList<RecordedUiaEvent> Events {
        get {
            lock (events) {
                return [.. events];
            }
        }
    }

    /// <summary>Forgets the events recorded so far.</summary>
    public void Clear() {
        lock (events) {
            events.Clear();
        }
    }

    /// <summary>Stops recording. Call it off the GUI thread, as the constructor.</summary>
    public void Dispose() {
        if (disposed) {
            return;
        }

        disposed = true;
        Automation.RemoveAutomationPropertyChangedEventHandler(element, onPropertyChanged);
        Automation.RemoveAutomationEventHandler(TextPattern.TextSelectionChangedEvent, element, onEvent);
        Automation.RemoveAutomationEventHandler(TextPattern.TextChangedEvent, element, onEvent);
    }

    private void Record(string name) {
        var arrivedAt = Stopwatch.GetTimestamp();
        lock (events) {
            events.Add(new RecordedUiaEvent(name, arrivedAt));
        }
    }
}
