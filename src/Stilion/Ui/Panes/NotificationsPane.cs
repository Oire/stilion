using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Oire.Stilion.Notifications;
using Oire.Stilion.Ui.Commands;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The Notifications page of the <see cref="BottomPane"/>: the window's notifications in a list, newest first,
/// each its sentence and time; under it, a button for each thing the selected one lets the user do, then Dismiss
/// and Clear All. In the list, Enter, as a double click, does the first of them and Delete dismisses, and its
/// context menu holds the same commands.
/// </summary>
/// <remarks>
/// <para>
/// Its controls are made the first time the page shows (<see cref="Build"/>), so a window that never shows it
/// starts no slower. A notification that comes or goes by itself never moves the focus, and leaves the same one
/// selected; one that replaces the selected one is selected in its place. After the user dismissed one, the list
/// has the focus, on the one after it, which the screen reader reads.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class NotificationsPane: Panel {
    /// <summary>The page's name in the bottom pane, which the session keeps (<see cref="BottomPanePage.Name"/>).</summary>
    internal const string PageName = "notifications";

    /// <summary>The space around and between the controls, in device-independent pixels.</summary>
    private const int GapWidth = 6;

    private readonly NotificationCenter center;
    private readonly INotificationWindow window;
    private readonly IAnnouncer announcer;

    /// <summary>The notifications listed, in the order of the list's items.</summary>
    private readonly List<Notification> listed = [];

    /// <summary>
    /// A button for each action of the notification that had the most so far; those the selected one has no use
    /// for are hidden.
    /// </summary>
    private readonly List<Button> actionButtons = [];

    /// <summary>The day the items' texts are of: those of another day give their date.</summary>
    private DateOnly listedOn;

    private ListBox? list;
    private Button? dismiss;
    private Button? clearAll;
    private BoxSizer? actionRow;

    /// <summary>Creates the page in <paramref name="parent"/>, with no control yet.</summary>
    /// <param name="parent">The bottom pane.</param>
    /// <param name="center">The app's notifications.</param>
    /// <param name="window">The window the page is in, whose notifications it lists.</param>
    /// <param name="announcer">Says that there is none, or nothing to do about one.</param>
    public NotificationsPane(Window parent, NotificationCenter center, INotificationWindow window, IAnnouncer announcer) : base(parent) {
        ArgumentNullException.ThrowIfNull(center);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(announcer);

        this.center = center;
        this.window = window;
        this.announcer = announcer;
    }

    /// <summary>What the page's tab and its list are named.</summary>
    internal static string PageTitle => _("Notifications");

    /// <summary>Whether the page has its controls, made as it first shows.</summary>
    [MemberNotNullWhen(true, nameof(list), nameof(dismiss), nameof(clearAll), nameof(actionRow))]
    internal bool IsBuilt => list is not null;

    /// <summary>What day it is; tests replace it.</summary>
    internal Func<DateOnly> ReadToday { get; set; } = static () => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>The list, once the page is built; null before.</summary>
    internal ListBox? List => list;

    /// <summary>The buttons shown, in the order Tab goes through them; none before the page is built.</summary>
    internal IReadOnlyList<Button> Buttons =>
        IsBuilt ? [.. actionButtons.Where(button => button.IsShown), dismiss, clearAll] : [];

    /// <summary>The notification selected in the list; null with none.</summary>
    internal Notification? Selected =>
        list?.SelectedIndex is { } index and >= 0 && index < listed.Count ? listed[index] : null;

    /// <summary>
    /// The item's text for <paramref name="notification"/>: its sentence, then the time it came, with the date
    /// unless that is <paramref name="today"/>.
    /// </summary>
    internal static string TextOf(Notification notification, DateOnly today) {
        ArgumentNullException.ThrowIfNull(notification);

        var time = notification.Time.LocalDateTime;
        // TRANSLATORS: A notification in the list: {0} is its sentence, {1} the time it came, or the date and time.
        return _p(
            "notification",
            "{0} {1}",
            notification.Message,
            time.ToString(DateOnly.FromDateTime(time) == today ? "t" : "g", CultureInfo.CurrentCulture)
        );
    }

    /// <summary>
    /// The page is about to show: makes its controls and lists the notifications, the first time; later, gives
    /// those of another day their date.
    /// </summary>
    [MemberNotNull(nameof(list), nameof(dismiss), nameof(clearAll), nameof(actionRow))]
    internal void Build() {
        if (IsBuilt) {
            if (ReadToday() is var today && today != listedOn) {
                var selected = list.SelectedIndex;
                listedOn = today;
                list.Set(listed.Select(notification => TextOf(notification, today)));
                Select(selected);
            }

            return;
        }

        listedOn = ReadToday();
        StaticText label = new(this, PageTitle);
        // A sentence wider than the list scrolls sideways, rather than being cut off.
        list = new ListBox(this, style: ListBoxStyle.Single | ListBoxStyle.HorizontalScrollBar) { AccessibleName = PageTitle };
        // TRANSLATORS: Takes the selected notification off the list.
        dismiss = new Button(this, _("&Dismiss"));
        clearAll = new Button(this, _("&Clear All"));
        list.SelectionChanged += (_, _) => ShowActions();
        list.ItemDoubleClicked += (_, _) => RunAction(0);
        list.ContextMenuRequested += OnListContextMenu;
        dismiss.Click += (_, _) => DismissSelected();
        clearAll.Click += (_, _) => ClearAll();

        var gap = FromDip(GapWidth);
        actionRow = new BoxSizer(Orientation.Horizontal);
        // What the window is too narrow for goes under the rest.
        WrapSizer row = new(Orientation.Horizontal, WrapSizerFlags.RemoveLeadingSpaces);
        row.Add(actionRow);
        row.Add(dismiss, ButtonFlags());
        row.Add(clearAll, ButtonFlags());
        BoxSizer column = new(Orientation.Vertical);
        column.Add(label, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, gap));
        column.Add(list, new SizerFlags(1).Expand().Border(Direction.All, gap));
        column.Add(row, new SizerFlags().Expand().Border(Direction.Left | Direction.Right, gap));
        Sizer = column;
        Relist();
    }

    /// <summary>
    /// Lists the window's notifications as they are now, changing only the items that did, and moving neither the
    /// focus nor the selection from the notification it's on; does nothing until the page is built.
    /// </summary>
    internal void Relist() {
        if (!IsBuilt) {
            return;
        }

        var now = center.For(window);
        var selected = Selected;
        var selectedIndex = list.SelectedIndex;
        for (var index = listed.Count - 1; index >= 0; index--) {
            if (!now.Contains(listed[index])) {
                list.Delete(index);
                listed.RemoveAt(index);
            }
        }

        for (var index = 0; index < now.Count; index++) {
            if (index == listed.Count || !ReferenceEquals(listed[index], now[index])) {
                list.Insert(TextOf(now[index], listedOn), index);
                listed.Insert(index, now[index]);
            }
        }

        // The same one, the one in its place, or else the one after it.
        var target = selected is null ? 0 : listed.IndexOf(selected);
        if (target < 0) {
            target = listed.FindIndex(notification => notification.Replaces(selected!));
        }

        if (target < 0) {
            target = selectedIndex;
        }

        Select(Math.Min(target, listed.Count - 1));
        ShowActions();
    }

    /// <summary>
    /// Gives the list the focus, on <paramref name="notification"/>, or on the newest one when it's null or gone:
    /// the screen reader reads it, or it's said when there is none.
    /// </summary>
    internal void ShowNotification(Notification? notification) {
        Build();
        var index = notification is null ? 0 : Math.Max(0, listed.IndexOf(notification));
        var isMoving = !list.HasFocus || index != list.SelectedIndex;
        Select(Math.Min(index, listed.Count - 1));
        ShowActions();
        FocusList();
        if (listed.Count == 0) {
            TellNone();
        } else if (!isMoving) {
            // Nothing moved, so the screen reader has nothing to say by itself.
            announcer.Announce(list.SelectedItem, AnnouncementPriority.Medium);
        }
    }

    /// <summary>
    /// The user came to the page: gives the list the focus, on the notification it's on, which the screen reader
    /// reads, or says that there is none.
    /// </summary>
    internal void FocusPage() {
        FocusList();
        if (listed.Count == 0) {
            TellNone();
        }
    }

    private void FocusList() {
        Build();
        list.SetFocus();
    }

    /// <summary>
    /// Takes Enter, which does the selected notification's first action, and Delete, which dismisses it, pressed
    /// with no modifier in the list. The window gives it each key from its <c>CharHook</c>: the panel's own
    /// keyboard navigation would take Enter for a default button's before the list had it.
    /// </summary>
    /// <returns>Whether the key was taken; one that wasn't goes on to the focused control.</returns>
    internal bool HandleKey(KeyCode key, KeyModifiers modifiers) {
        if (modifiers != KeyModifiers.None || list is not { HasFocus: true }) {
            return false;
        }

        switch (key) {
            case KeyCode.Return:
            case KeyCode.NumpadEnter:
                RunAction(0);
                return true;
            case KeyCode.Delete:
            case KeyCode.NumpadDelete:
                DismissSelected();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The context menu as it would open now: what the selected notification lets the user do, then Dismiss and
    /// Clear All, as the buttons have them. The caller disposes it.
    /// </summary>
    internal Menu BuildMenu() {
        Menu menu = new();
        var actions = Selected?.Actions ?? [];
        for (var i = 0; i < actions.Count; i++) {
            var index = i;
            // The first one's key and Dismiss's are the list's own.
            menu.Append(StandardId.Any, i == 0 ? $"{actions[i].Label}\t{KeyNames.Show("Enter")}" : actions[i].Label).Click += (_, _) => RunAction(index);
        }

        if (actions.Count > 0) {
            menu.AppendSeparator();
        }

        menu.Append(StandardId.Any, $"{_("&Dismiss")}\t{KeyNames.Show("Delete")}").Click += (_, _) => DismissSelected();
        menu.Append(StandardId.Any, _("&Clear All")).Click += (_, _) => ClearAll();
        return menu;
    }

    private SizerFlags ButtonFlags() => new SizerFlags().Border(Direction.Right | Direction.Bottom, FromDip(GapWidth));

    /// <summary>Selects the item at <paramref name="index"/>, -1 for none, unless it is already.</summary>
    private void Select(int index) {
        if (list!.SelectedIndex != index) {
            list.SelectedIndex = index;
        }
    }

    /// <summary>
    /// Gives the selected notification its buttons. The one with the focus keeps it, unless the notification has
    /// no use for it: the list takes the focus then, so it never stays in a hidden window.
    /// </summary>
    private void ShowActions() {
        if (!IsBuilt) {
            return;
        }

        var actions = Selected?.Actions ?? [];
        while (actionButtons.Count < actions.Count) {
            var index = actionButtons.Count;
            Button button = new(this, actions[index].Label);
            button.Click += (_, _) => RunAction(index);
            button.MoveBeforeInTabOrder(dismiss);
            actionRow.Add(button, ButtonFlags());
            actionButtons.Add(button);
        }

        for (var i = 0; i < actionButtons.Count; i++) {
            var button = actionButtons[i];
            if (i >= actions.Count) {
                if (button.HasFocus) {
                    list.SetFocus();
                }

                button.Hide();
                continue;
            }

            if (!String.Equals(button.Label, actions[i].Label, StringComparison.Ordinal)) {
                button.Label = actions[i].Label;
            }

            button.Show();
        }

        if (listed.Count == 0 && (dismiss.HasFocus || clearAll.HasFocus)) {
            list.SetFocus();
        }

        dismiss.IsEnabled = listed.Count > 0;
        clearAll.IsEnabled = listed.Count > 0;
        Layout();
    }

    /// <summary>Does the selected notification's action at <paramref name="index"/>, or says that it has none.</summary>
    private void RunAction(int index) {
        if (Selected is not { } notification) {
            TellNone();
            return;
        }

        if (index >= notification.Actions.Count) {
            // TRANSLATORS: Said when Enter is pressed on a notification that has no button of its own.
            announcer.Announce(_("This notification has no action."), AnnouncementPriority.Medium);
            return;
        }

        var action = notification.Actions[index];
        if (action.Dismisses) {
            // First, so what the action shows, and the focus it moves, come after.
            center.Dismiss(notification);
            FocusPage();
        }

        action.Run();
    }

    /// <summary>Dismisses the selected notification; the list has the focus, on the one after it.</summary>
    private void DismissSelected() {
        if (Selected is not { } notification) {
            TellNone();
            return;
        }

        center.Dismiss(notification);
        FocusPage();
    }

    /// <summary>Dismisses every notification listed, and says that there is none left.</summary>
    private void ClearAll() {
        center.Clear(window);
        FocusPage();
    }

    /// <summary>Says that the list is empty, which screen readers don't make clear by themselves.</summary>
    private void TellNone() => announcer.Announce(_("There are no notifications."), AnnouncementPriority.Medium);

    /// <summary>
    /// Opens the context menu for the item clicked, selected first, or from the keyboard for the selected one, at
    /// the list's top left corner.
    /// </summary>
    private void OnListContextMenu(object? sender, ContextMenuEventArgs e) {
        var position = new Point(0, 0);
        if (e.Position != Point.Default) {
            position = list!.ScreenToClient(e.Position);
            if (list.HitTest(position) is var clicked and >= 0) {
                Select(clicked);
                ShowActions();
            }
        }

        if (Selected is null) {
            TellNone();
            return;
        }

        using var menu = BuildMenu();
        // Modal: the item chosen runs its command before it returns.
        list!.PopupMenu(menu, position);
    }
}
