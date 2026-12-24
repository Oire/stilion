using System.Windows.Automation;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Records the UI Automation events a screen reader speaks for a tree or a list: the focus coming to it or to an item, an
/// item selected, and a new name. UI Automation makes them of the control's WinEvents, in a client's process.
/// </summary>
/// <remarks>Create it and dispose of it off the GUI thread, as <see cref="UiaEventRecorder"/>.</remarks>
internal sealed class UiaTreeEventRecorder: IDisposable {
    private readonly AutomationElement tree;
    private readonly AutomationFocusChangedEventHandler onFocus;
    private readonly AutomationEventHandler onSelected;
    private readonly AutomationPropertyChangedEventHandler onName;
    private readonly List<string> events = [];

    /// <summary>The item selected last, as far as the events told; null for none.</summary>
    private AutomationElement? selected;

    private bool disposed;

    /// <summary>Starts recording the events of the tree <paramref name="window"/>, its items included.</summary>
    /// <exception cref="InvalidOperationException">On the GUI thread.</exception>
    public UiaTreeEventRecorder(nint window) {
        if (Application.IsGuiThread) {
            throw new InvalidOperationException(
                "A UI Automation recorder on the GUI thread would deadlock; create it on the test thread."
            );
        }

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
        Automation.AddAutomationFocusChangedEventHandler(onFocus);
        Automation.AddAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, tree, TreeScope.Subtree, onSelected);
        Automation.AddAutomationPropertyChangedEventHandler(tree, TreeScope.Subtree, onName, AutomationElement.NameProperty);
    }

    /// <summary>What was recorded, each the kind of event and the name of what it was about.</summary>
    public IReadOnlyList<string> Events {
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
        Automation.RemoveAutomationPropertyChangedEventHandler(tree, onName);
        Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, tree, onSelected);
        Automation.RemoveAutomationFocusChangedEventHandler(onFocus);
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
