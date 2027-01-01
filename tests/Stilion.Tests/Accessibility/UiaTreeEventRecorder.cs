using System.Windows.Automation;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Records the UI Automation events a screen reader speaks for a tree or a list: the focus coming to it or to an item, an
/// item selected, and a new name. UI Automation makes them of the control's WinEvents, in a client's process.
/// </summary>
/// <remarks>
/// <para>Create it and dispose of it off the GUI thread, as <see cref="UiaEventRecorder"/>.</para>
/// <para>
/// With JAWS running, the client could be deaf for 20 seconds, so that silence proved nothing. It makes these events in
/// this process, on one thread that also sets a WinEvent hook for each kind of event listened to. JAWS's own hook of UI
/// Automation (<c>uiahooks.dll</c>), which is in this process too, starts listening on that very thread, as it raises an
/// event: for each hook that isn't set yet, the thread then waits two seconds for itself. So call
/// <see cref="PrepareClient"/>, which has them all set, before a test's window opens, and <see cref="CatchUp"/>, which
/// proves that the client hears, before reading or clearing <see cref="Events"/>. A client in another process that uses Windows' own UI Automation has none of this: it hears the
/// first event at once.
/// </para>
/// </remarks>
internal sealed class UiaTreeEventRecorder: IDisposable {
    /// <summary>How long the client may take to tell of an event: far more than it ever took with JAWS running.</summary>
    private static readonly TimeSpan CatchUpTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The events the client makes of WinEvents.</summary>
    private static readonly AutomationEvent[] EventKinds = [
        InvokePattern.InvokedEvent,
        SelectionItemPattern.ElementAddedToSelectionEvent,
        SelectionItemPattern.ElementRemovedFromSelectionEvent,
        SelectionItemPattern.ElementSelectedEvent,
        SelectionPattern.InvalidatedEvent,
        TextPattern.TextSelectionChangedEvent,
    ];

    /// <summary>The properties whose changes the client makes of WinEvents.</summary>
    private static readonly AutomationProperty[] Properties = [
        AutomationElement.HasKeyboardFocusProperty,
        AutomationElement.IsEnabledProperty,
        AutomationElement.IsOffscreenProperty,
        AutomationElement.NameProperty,
        ExpandCollapsePattern.ExpandCollapseStateProperty,
        RangeValuePattern.ValueProperty,
        ScrollPattern.HorizontalScrollPercentProperty,
        ScrollPattern.VerticalScrollPercentProperty,
        SelectionItemPattern.IsSelectedProperty,
        TogglePattern.ToggleStateProperty,
        ValuePattern.ValueProperty,
    ];

    private static readonly Lazy<Task> Preparation = new(PrepareClientOnce);

    /// <summary>The tree nobody sees that <see cref="CatchUp"/> raises its event on: one recorded may be gone by then.</summary>
    private static nint markedWindow;

    private readonly AutomationElement tree;
    private readonly AutomationElement marked;
    private readonly AutomationFocusChangedEventHandler onFocus;
    private readonly AutomationEventHandler onSelected;
    private readonly AutomationPropertyChangedEventHandler onName;
    private readonly AutomationEventHandler onMark;
    private readonly List<string> events = [];

    /// <summary>The item selected last, as far as the events told; null for none.</summary>
    private AutomationElement? selected;

    /// <summary>Ends once the event <see cref="CatchUp"/> raised is heard; null for none raised.</summary>
    private TaskCompletionSource? mark;

    private bool disposed;

    /// <summary>Starts recording the events of the tree <paramref name="window"/>, its items included.</summary>
    /// <exception cref="InvalidOperationException">On the GUI thread, or before <see cref="PrepareClient"/>.</exception>
    public UiaTreeEventRecorder(nint window) {
        if (Application.IsGuiThread) {
            throw new InvalidOperationException(
                "A UI Automation recorder on the GUI thread would deadlock; create it on the test thread."
            );
        }

        if (markedWindow == 0) {
            throw new InvalidOperationException("The client isn't prepared: call PrepareClient first.");
        }

        marked = AutomationElement.FromHandle(markedWindow);
        tree = AutomationElement.FromHandle(window);
        if (tree.TryGetCurrentPattern(SelectionPattern.Pattern, out var pattern)) {
            selected = ((SelectionPattern)pattern).Current.GetSelection().FirstOrDefault();
        }

        onFocus = (sender, _) => Record("focus", sender);
        onSelected = (sender, _) => {
            if (IsNewSelection(sender)) {
                Record("selected", sender);
            }
        };
        onName = (sender, _) => Record("name", sender);
        onMark = (_, _) => {
            lock (events) {
                mark?.TrySetResult();
            }
        };
        Automation.AddAutomationFocusChangedEventHandler(onFocus);
        Automation.AddAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, tree, TreeScope.Subtree, onSelected);
        Automation.AddAutomationPropertyChangedEventHandler(tree, TreeScope.Subtree, onName, AutomationElement.NameProperty);
        Automation.AddAutomationEventHandler(SelectionPattern.InvalidatedEvent, marked, TreeScope.Element, onMark);
    }

    /// <summary>What was recorded, each the kind of event and the name of what it was about.</summary>
    public IReadOnlyList<string> Events {
        get {
            lock (events) {
                return [.. events];
            }
        }
    }

    /// <summary>
    /// Has the client set all its hooks, for as long as the process runs, so it never waits for one while it raises an event.
    /// Only the first call does anything.
    /// </summary>
    public static Task PrepareClient() => Preparation.Value;

    /// <summary>
    /// Waits until every selection and name raised so far is recorded: raises an event of its own, which no list or tree of
    /// Stilion's does, and waits until it's heard behind them. So the recorder isn't deaf, and what it didn't record wasn't
    /// raised.
    /// </summary>
    /// <exception cref="TimeoutException">The client told of nothing.</exception>
    public async Task CatchUp() {
        TaskCompletionSource heard = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (events) {
            mark = heard;
        }

        NativeMethods.NotifyWinEvent(WinEvent.ObjectSelectionWithin, markedWindow, ObjectId.Client, 0);
        try {
            await heard.Task.WaitAsync(CatchUpTimeout);
        } catch (TimeoutException error) {
            throw new TimeoutException("The UI Automation client told of no event, so its silence proves nothing.", error);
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
        Automation.RemoveAutomationEventHandler(SelectionPattern.InvalidatedEvent, marked, onMark);
        Automation.RemoveAutomationPropertyChangedEventHandler(tree, onName);
        Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, tree, onSelected);
        Automation.RemoveAutomationFocusChangedEventHandler(onFocus);
    }

    /// <summary>
    /// Listens to the focus, and to every kind of event the client makes of WinEvents, in a list and a tree nobody sees, for
    /// as long as the process runs.
    /// </summary>
    private static async Task PrepareClientOnce() {
        var windows = await Gui.Run(() => {
            // Never shown, and never destroyed: the hooks go with the last window that needs them.
            Frame frame = new(null, nameof(UiaTreeEventRecorder));
            return new[] { new ListBox(frame, ["item"]).NativeHandle, new TreeCtrl(frame).NativeHandle };
        });
        // Before the others: with them there, starting to listen to the focus takes the client two seconds. Two of them, since
        // it doesn't count the first, and would stop as a recorder goes, then start again with the next.
        Automation.AddAutomationFocusChangedEventHandler(static (_, _) => { });
        Automation.AddAutomationFocusChangedEventHandler(static (_, _) => { });
        foreach (var window in windows) {
            var element = AutomationElement.FromHandle(window);
            foreach (var kind in EventKinds) {
                Automation.AddAutomationEventHandler(kind, element, TreeScope.Element, static (_, _) => { });
            }

            Automation.AddStructureChangedEventHandler(element, TreeScope.Element, static (_, _) => { });
            Automation.AddAutomationPropertyChangedEventHandler(element, TreeScope.Element, static (_, _) => { }, Properties);
        }

        markedWindow = windows[^1];
    }

    /// <summary>
    /// Whether the item is selected now and wasn't before: the managed client also tells of a selection when an item has
    /// any other new state, such as a file just expanded.
    /// </summary>
    private bool IsNewSelection(object sender) {
        try {
            var element = (AutomationElement)sender;
            if (!element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern)
                || !((SelectionItemPattern)pattern).Current.IsSelected) {
                return false;
            }

            lock (events) {
                if (element.Equals(selected)) {
                    return false;
                }

                selected = element;
                return true;
            }
        } catch (ElementNotAvailableException) {
            // Gone meanwhile: recorded as such.
            return true;
        }
    }

    private void Record(string kind, object sender) {
        string name;
        try {
            var element = (AutomationElement)sender;
            // The focus events are the whole desktop's.
            if (element.Current.ProcessId != Environment.ProcessId) {
                return;
            }

            name = element.Current.Name;
        } catch (ElementNotAvailableException) {
            name = "gone";
        }

        lock (events) {
            events.Add($"{kind}: {name}");
        }
    }
}
