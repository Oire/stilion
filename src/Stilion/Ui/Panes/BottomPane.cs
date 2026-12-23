using WxKit;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The bottom pane, which the user knows as the panel: a notebook under the editor tabs whose pages
/// are their owners', in the order they were added. <see cref="BottomPaneSplitter"/> shows, hides and
/// sizes it.
/// </summary>
/// <remarks>
/// <para>
/// An owner adds its page as the window is made, before the session is restored, so the session finds
/// the page it kept. The window's own Notifications page (<see cref="NotificationsPane"/>) is always there. A
/// page that takes time to make makes its controls only when it's about to show
/// (<see cref="BottomPanePage.Build"/>), which a window that keeps the pane hidden never pays for.
/// </para>
/// <para>
/// Shift+Tab from a page's first control goes to the tabs, where the arrows go from page to page.
/// Choosing a page through <see cref="Select"/> never moves the focus from elsewhere. Every member
/// must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class BottomPane: Notebook {
    private readonly List<BottomPanePage> pages = [];

    /// <summary>Creates the pane in <paramref name="parent"/>, with no page.</summary>
    public BottomPane(Window parent) : base(parent) {
        PageChanged += (_, e) => {
            e.Skip();
            if (IsShown) {
                BuildCurrent();
            }
        };
    }

    /// <summary>The page whose tab shows; null while the pane has none.</summary>
    internal BottomPanePage? Current => SelectedIndex is var index and >= 0 && index < pages.Count ? pages[index] : null;

    /// <summary>Adds <paramref name="page"/> after the others; the first one added is current.</summary>
    /// <exception cref="ArgumentException">The page has no name, or another page has it.</exception>
    internal void Add(BottomPanePage page) {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(page.Name);
        if (IndexOf(page.Name) >= 0) {
            throw new ArgumentException($"The bottom pane has a page named {page.Name} already.", nameof(page));
        }

        pages.Add(page);
        AddPage(page.Window, page.Label);
    }

    /// <summary>Makes the page named <paramref name="name"/> current.</summary>
    /// <returns>Whether there is such a page; without one, the current page stays.</returns>
    internal bool Select(string name) {
        ArgumentNullException.ThrowIfNull(name);

        var index = IndexOf(name);
        if (index < 0) {
            return false;
        }

        if (SelectedIndex != index) {
            SelectedIndex = index;
        }

        return true;
    }

    /// <summary>
    /// Has the current page make its controls, if it hasn't yet; called just before the pane shows, as it is
    /// when another page becomes current.
    /// </summary>
    internal void BuildCurrent() => Current?.Build?.Invoke();

    /// <summary>Gives the focus to the current page's first control; does nothing with no page.</summary>
    internal void FocusCurrent() => Current?.Focus();

    /// <summary>The index of the page named <paramref name="name"/>; -1 when there's none.</summary>
    private int IndexOf(string name) => pages.FindIndex(page => String.Equals(page.Name, name, StringComparison.Ordinal));
}
