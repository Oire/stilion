using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// Ctrl+Tab and Ctrl+Shift+Tab: Window, Next Tab and Previous Tab, in the order the setting
/// (<see cref="CtrlTabOrder"/>) chooses.
/// </summary>
/// <remarks>
/// <para>
/// In tab order, each press switches at once, and the editor that takes the focus is named after its
/// document, which the screen reader says as the focus moves; nothing is announced.
/// </para>
/// <para>
/// In most-recently-used order, holding Ctrl and pressing Tab goes through the documents, the one
/// used last first, without switching, and announces each one's name; releasing Ctrl switches to
/// the one announced last, and Escape, with Ctrl still held, stays where it was and says so. The
/// order stays as it was at the first press until Ctrl is released. The release is heard wherever
/// the focus is in the window: in an editor, the explorer's tree, the tab strip or the empty area
/// (<see cref="Watch(Window)"/>), and else when the window next goes idle
/// (<see cref="ReleaseIfControlUp"/>), so a choice never waits to switch later, on another key. The command run without Ctrl
/// held, from the Window menu, switches at once to the document used before the current one, or,
/// for Previous Tab, to the one used longest ago.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class TabSwitcher {
    private readonly EditorTabs tabs;
    private readonly IAnnouncer announcer;
    private readonly Func<CtrlTabOrder> getOrder;
    private List<EditorPage>? choices;
    private int chosen;

    /// <summary>Switches between the pages of <paramref name="tabs"/>, announcing through <paramref name="announcer"/>.</summary>
    /// <param name="tabs">The tabs to switch between.</param>
    /// <param name="announcer">What says each document's name while Ctrl is held.</param>
    /// <param name="getOrder">The order the setting chooses, read at each press.</param>
    public TabSwitcher(EditorTabs tabs, IAnnouncer announcer, Func<CtrlTabOrder> getOrder) {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(announcer);
        ArgumentNullException.ThrowIfNull(getOrder);

        this.tabs = tabs;
        this.announcer = announcer;
        this.getOrder = getOrder;

        foreach (var page in tabs.Pages) {
            Watch(page.Editor, hasOwnHandler: true);
        }

        tabs.PageAdded += (_, page) => Watch(page.Editor, hasOwnHandler: true);
        // A page closed while Ctrl is held: the order is no longer the one announced.
        tabs.PagesChanged += (_, _) => {
            if (choices is not null && choices.Any(page => !tabs.Pages.Contains(page))) {
                choices = null;
            }
        };
    }

    /// <summary>Whether Ctrl is held after Ctrl+Tab in most-recently-used order: a document is announced, not yet switched to.</summary>
    internal bool IsChoosing => choices is not null;

    /// <summary>
    /// The document announced last while Ctrl is held, which releasing Ctrl switches to; null when
    /// not choosing.
    /// </summary>
    internal EditorPage? Chosen => choices?[chosen];

    /// <summary>
    /// Whether Ctrl is down as of the keyboard message the GUI thread took last, the one that ran
    /// the command; tests set the thread's keyboard state.
    /// </summary>
    internal static bool IsControlDown => NativeMethods.GetKeyState(VirtualKey.Control) < 0;

    /// <summary>Whether there's another document to switch to.</summary>
    internal bool CanSwitch => tabs.Count > 1;

    /// <summary>Window, Next Tab (Ctrl+Tab).</summary>
    internal void Next() => Move(1);

    /// <summary>Window, Previous Tab (Ctrl+Shift+Tab).</summary>
    internal void Previous() => Move(-1);

    /// <summary>Ctrl released while choosing: switches to the document announced last.</summary>
    internal void Release() {
        if (Chosen is not { } page) {
            return;
        }

        choices = null;
        tabs.Select(page);
    }

    /// <summary>Escape while choosing: stays in the current document, and says its name.</summary>
    internal void Cancel() {
        if (choices is null) {
            return;
        }

        choices = null;
        if (tabs.Current is { } page) {
            announcer.Announce(page.DocumentName, AnnouncementPriority.High);
        }
    }

    /// <summary>
    /// Stops choosing without switching or saying anything: the window went to the background
    /// while Ctrl was held, and the release may never come.
    /// </summary>
    internal void Forget() => choices = null;

    /// <summary>
    /// The window went idle: when Ctrl is up while choosing, its release came to a control nothing
    /// watches, and the switch happens now (<see cref="Release"/>), as it would have then.
    /// </summary>
    internal void ReleaseIfControlUp() {
        if (choices is not null && !IsControlDown) {
            Release();
        }
    }

    /// <summary>
    /// Takes Escape while choosing, from wherever the focus is in the window (its <c>CharHook</c>):
    /// stays in the current document and says so (<see cref="Cancel"/>).
    /// </summary>
    /// <returns>Whether the key was taken.</returns>
    internal bool HandleKey(KeyCode key) {
        if (choices is null || key != KeyCode.Escape) {
            return false;
        }

        Cancel();
        return true;
    }

    /// <summary>
    /// Listens to <paramref name="window"/>, a control of the window that can have the focus, for
    /// Ctrl released and Escape while choosing.
    /// </summary>
    /// <param name="window">The control.</param>
    /// <param name="hasOwnHandler">
    /// Whether the control's owner handles its keys already and decides which go on to the control, as
    /// <see cref="EditorPage"/> does: this then leaves that as it is. The handlers of one event share it, so
    /// skipping it here would give the control a key its owner took, and Enter would break the line twice.
    /// </param>
    internal void Watch(Window window, bool hasOwnHandler = false) {
        ArgumentNullException.ThrowIfNull(window);

        window.KeyUp += (_, e) => {
            e.Skip();
            if (e.KeyCode == KeyCode.Control) {
                Release();
            }
        };
        window.KeyDown += (_, e) => {
            if (choices is not null && e.KeyCode == KeyCode.Escape) {
                Cancel();
                e.Skip(false);
            } else if (!hasOwnHandler) {
                e.Skip();
            }
        };
    }

    /// <summary>Goes <paramref name="step"/> documents on, 1 forward or -1 back, in the setting's order.</summary>
    private void Move(int step) {
        if (!CanSwitch || tabs.Current is not { } current) {
            return;
        }

        if (getOrder() == CtrlTabOrder.TabOrder) {
            choices = null;
            var pages = tabs.Pages;
            var index = IndexOf(pages, current);
            tabs.Select(pages[Wrap(index + step, pages.Count)]);
            return;
        }

        // A choice whose release went unheard, with Ctrl up now: it's over, and this press starts anew.
        if (choices is not null && !IsControlDown) {
            choices = null;
        }

        if (choices is null) {
            List<EditorPage> recent = [.. tabs.RecentlyUsed];
            var first = Wrap(step, recent.Count);
            if (!IsControlDown) {
                // From the menu: nothing tells when the choice ends.
                tabs.Select(recent[first]);
                return;
            }

            choices = recent;
            chosen = first;
        } else {
            chosen = Wrap(chosen + step, choices.Count);
        }

        // Each name cuts off the one before, as the user presses Tab again before it ends.
        announcer.Announce(choices[chosen].DocumentName, AnnouncementPriority.High);
    }

    private static int IndexOf(IReadOnlyList<EditorPage> pages, EditorPage page) {
        for (var i = 0; i < pages.Count; i++) {
            if (ReferenceEquals(pages[i], page)) {
                return i;
            }
        }

        return 0;
    }

    /// <summary><paramref name="index"/> brought into 0 to <paramref name="count"/> - 1, going round.</summary>
    private static int Wrap(int index, int count) => ((index % count) + count) % count;
}
