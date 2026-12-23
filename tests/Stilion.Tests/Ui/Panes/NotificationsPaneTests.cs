using AwesomeAssertions;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// The Notifications page: made only as it first shows; View, Notifications (Ctrl+K N) with the newest one
/// selected; the names and roles a screen reader hears, in Tab's order; the buttons that follow the selection;
/// Enter, Delete, the context menu; and a notification posted, which is told once and never moves the focus nor
/// the selection, wherever the focus is.
/// </summary>
/// <remarks>The windows are shown in the background, never activated, as in <see cref="PaneNavigatorTests"/>.</remarks>
public sealed class NotificationsPaneTests {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>How long events that shouldn't come are given to come.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Shows a main window, the focus in its editor, whose center takes Stilion for the application in use; runs
    /// <paramref name="body"/>; and destroys the window.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, CapturingAnnouncer, Task> body) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        window.Notifications.IsAppActive = static () => true;
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
            announcer.Clear();
            await body(window, announcer);
        } finally {
            window.Destroy();
        }
    });

    private static Task WithWindow(Action<MainWindow, CapturingAnnouncer> body) => WithWindow((window, announcer) => {
        body(window, announcer);
        return Task.CompletedTask;
    });

    /// <summary>Posts a notification of <paramref name="message"/> with <paramref name="actions"/>, and gives it back.</summary>
    private static Notification Post(MainWindow window, string message, params NotificationAction[] actions) {
        Notification notification = new() { Message = message, Actions = actions };
        window.Notifications.Post(notification);
        return notification;
    }

    /// <summary>Presses Ctrl+K N, given to the window as CharHook gives it, and gives the page's list, which has the focus.</summary>
    private static async Task<ListBox> OpenPage(MainWindow window) {
        window.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.HandleKey((KeyCode)'N', KeyModifiers.None).Should().BeTrue();
        await Gui.WaitUntil(() => window.NotificationsPane.List is { HasFocus: true });
        return window.NotificationsPane.List!;
    }

    /// <summary>
    /// Presses <paramref name="key"/> in the list, given to the window as its CharHook gives it, which wxWidgets
    /// raises for no key posted to a window but Escape.
    /// </summary>
    private static void Press(MainWindow window, KeyCode key) =>
        window.HandleKey(key, KeyModifiers.None).Should().BeTrue();

    /// <summary>The sentences of the list's items, without their times.</summary>
    private static IEnumerable<string> Sentences(MainWindow window) =>
        window.NotificationsPane.List!.Items.Select(item => item[..(item.IndexOf('.', StringComparison.Ordinal) + 1)]);

    /// <summary>The labels of the buttons shown, in Tab's order.</summary>
    private static IEnumerable<string> ButtonLabels(MainWindow window) =>
        window.NotificationsPane.Buttons.Select(button => button.Label);

    [Fact]
    public Task ItsControlsAreMadeOnlyAsItFirstShows() => WithWindow(async (window, _) => {
        var pane = window.NotificationsPane;
        window.BottomPane.Current!.Name.Should().Be(NotificationsPane.PageName);
        Post(window, "Early.");
        pane.IsBuilt.Should().BeFalse("a start with the panel hidden pays for nothing");
        pane.Buttons.Should().BeEmpty();

        await KeyPresser.PostWithControl(window.Editor.NativeHandle, 'J', () => pane.List is { HasFocus: true });

        Sentences(window).Should().Equal("Early.");
        pane.List!.SelectedIndex.Should().Be(0);
    });

    [Fact]
    public Task TheSessionsShownPanelComesBackWithItAndTheFocusStays() => WithWindow(async (window, announcer) => {
        Post(window, "Kept.");
        announcer.Clear();

        await window.RestoreAsync(new WindowState {
            BottomPaneVisible = true,
            BottomPanePage = NotificationsPane.PageName,
            Tabs = [new TabState { UntitledName = "Untitled 1" }],
            ActiveTab = 0,
        });

        Sentences(window).Should().Equal("Kept.");
        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().BeEmpty();
        window.CaptureState(null, _ => null).BottomPanePage.Should().Be(NotificationsPane.PageName);
    });

    [Fact]
    public Task CtrlKNShowsThePageWithTheNewestSelectedAndTheFocusInTheList() => WithWindow(async (window, announcer) => {
        Post(window, "Old.");
        Post(window, "New.");
        announcer.Clear();

        var list = await OpenPage(window);

        window.PanelSplitter.IsPaneShown.Should().BeTrue();
        Sentences(window).Should().Equal("New.", "Old.");
        list.SelectedIndex.Should().Be(0);
        announcer.Messages.Should().ContainSingle("the list reads the notification itself").Which.Should().StartWith("Ctrl+K was pressed");

        // From another notification of the list, back to the newest; there already, it's said.
        KeyPresser.PressKey(list.NativeHandle, KeyPresser.DownArrow);
        list.SelectedIndex.Should().Be(1);
        await OpenPage(window);
        list.SelectedIndex.Should().Be(0);
        announcer.Clear();
        await OpenPage(window);
        announcer.Messages.Should().HaveCount(2).And.HaveElementAt(1, list.Items[0]);
    });

    [Fact]
    public Task WithNoneItSaysSoAndSoDoItsKeys() => WithWindow(async (window, announcer) => {
        var list = await OpenPage(window);

        announcer.Messages[^1].Should().Be("There are no notifications.");
        window.NotificationsPane.Buttons.Should().OnlyContain(button => !button.IsEnabled);
        announcer.Clear();
        Press(window, KeyCode.Delete);
        Press(window, KeyCode.Return);
        KeyPresser.OpenContextMenuFromTheKeyboard(list.NativeHandle);
        announcer.Messages.Should().Equal(Enumerable.Repeat("There are no notifications.", 3));
    });

    // The tabs' name alone says nothing of what is on the page.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ComingToThePageWithNoneSaysSo(bool isWithTheCommand) => WithWindow(async (window, announcer) => {
        if (isWithTheCommand) {
            window.Commands.Run(CommandId.Panel).Should().BeTrue();
        } else {
            window.PanelSplitter.ShowPane();
            announcer.Messages.Should().BeEmpty("the user isn't there");
            await KeyPresser.Post(window.Editor.NativeHandle, KeyPresser.F6, () => window.NotificationsPane.List is { HasFocus: true });
        }

        window.NotificationsPane.List!.HasFocus.Should().BeTrue();
        announcer.Messages.Should().Equal("There are no notifications.");

        // With one, the list reads it.
        window.Tabs.FocusCurrent();
        Post(window, "One.");
        announcer.Clear();
        window.BottomPane.FocusCurrent();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task AnActionThatDismissesTheLastOneSaysThatNoneIsLeft() => WithWindow(async (window, announcer) => {
        Post(window, "One.", new NotificationAction("&Do It", () => announcer.Announce("Done.", AnnouncementPriority.Medium)));
        var list = await OpenPage(window);
        announcer.Clear();

        Press(window, KeyCode.Return);

        announcer.Messages.Should().Equal("There are no notifications.", "Done.");
        list.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task NamesEveryControlInTheOrderTabGoesThroughThem() => WithWindow(async (window, _) => {
        Post(window, "An update is ready.", new NotificationAction("&Install", () => { }), new NotificationAction("&Skip", () => { }));
        var list = await OpenPage(window);
        var pane = window.NotificationsPane;

        MsaaChecker.ShouldBe(list, MsaaReader.RoleList, "Notifications");
        pane.Children.OfType<StaticText>().Single().Label.Should().Be("Notifications", "the label shows too");
        string[] names = ["Install", "Skip", "Dismiss", "Clear All"];
        pane.Buttons.Should().HaveCount(names.Length);
        Window focused = list;
        for (var i = 0; i < names.Length; i++) {
            var button = pane.Buttons[i];
            MsaaChecker.ShouldBe(button, MsaaReader.RolePushButton, names[i]);
            await KeyPresser.Post(focused.NativeHandle, KeyPresser.Tab, () => button.HasFocus);
            focused = button;
        }

        // Every letter opens one of them, and none of the menu bar's menus.
        ButtonLabels(window).Concat(window.MenuBar!.Menus.Select((_, position) => window.MenuBar.GetMenuLabel(position)))
            .Select(label => label[label.IndexOf('&', StringComparison.Ordinal) + 1])
            .Should().OnlyHaveUniqueItems();
        window.MenuBar!.FindItem((int)CommandId.Notifications)!.Label.Should().StartWith("N&otifications\tCtrl+K N");
    });

    [Fact]
    public Task EachItemIsItsSentenceAndTime() {
        var time = new DateTimeOffset(new DateTime(2026, 12, 23, 14, 5, 0, DateTimeKind.Local));
        Notification notification = new() { Message = "Done.", Time = time };

        return Gui.Run(() => {
            NotificationsPane.TextOf(notification, new DateOnly(2026, 12, 23)).Should().Be($"Done. {time.LocalDateTime:t}");
            NotificationsPane.TextOf(notification, new DateOnly(2026, 12, 24))
                .Should().Be($"Done. {time.LocalDateTime:g}", "the time alone would pass for today's");
        });
    }

    [Fact]
    public Task YesterdaysGiveTheirDateWhenThePageShowsAgain() => WithWindow(async (window, _) => {
        var older = Post(window, "One.");
        Post(window, "Two.");
        var list = await OpenPage(window);
        KeyPresser.PressKey(list.NativeHandle, KeyPresser.DownArrow);
        var tomorrow = DateOnly.FromDateTime(older.Time.LocalDateTime).AddDays(1);
        window.NotificationsPane.ReadToday = () => tomorrow;
        window.Commands.Run(CommandId.Panel);

        window.Commands.Run(CommandId.Panel);

        list.Items[1].Should().Be($"One. {older.Time.LocalDateTime:g}");
        list.SelectedIndex.Should().Be(1);
    });

    [Fact]
    public Task TheButtonsFollowTheSelection() => WithWindow(async (window, _) => {
        List<string> done = [];
        Post(window, "Two.", new NotificationAction("&One", () => done.Add("one")), new NotificationAction("&Two", () => done.Add("two"), dismisses: false));
        Post(window, "None.");
        var list = await OpenPage(window);
        ButtonLabels(window).Should().Equal("&Dismiss", "&Clear All");

        KeyPresser.PressKey(list.NativeHandle, KeyPresser.DownArrow);
        ButtonLabels(window).Should().Equal("&One", "&Two", "&Dismiss", "&Clear All");

        var second = window.NotificationsPane.Buttons[1];
        second.SetFocus();
        ButtonClicker.Click(window.NotificationsPane, second);
        done.Should().Equal("two");
        Sentences(window).Should().Equal(["None.", "Two."], "the action keeps its notification");
        second.HasFocus.Should().BeTrue();

        KeyPresser.PressKey(list.NativeHandle, KeyPresser.UpArrow);
        ButtonLabels(window).Should().Equal("&Dismiss", "&Clear All");
    });

    [Fact]
    public Task EnterRunsTheFirstActionWhichDismissesItsNotificationFirst() => WithWindow(async (window, announcer) => {
        var left = -1;
        Post(window, "Older.");
        Post(window, "Newer.", new NotificationAction("&Do It", () => left = window.Notifications.For(window).Count));
        var list = await OpenPage(window);
        announcer.Clear();

        Press(window, KeyCode.Return);

        left.Should().Be(1);
        Sentences(window).Should().Equal("Older.");
        list.SelectedIndex.Should().Be(0);
        announcer.Messages.Should().BeEmpty();

        Press(window, KeyCode.NumpadEnter);
        announcer.Messages.Should().Equal("This notification has no action.");
    });

    [Fact]
    public Task ItsKeysAreTheListsAlone() => WithWindow(async (window, _) => {
        Post(window, "One.");
        window.NotificationsPane.HandleKey(KeyCode.Delete, KeyModifiers.None).Should().BeFalse("the page isn't made");
        await OpenPage(window);
        window.NotificationsPane.HandleKey(KeyCode.Delete, KeyModifiers.Shift).Should().BeFalse();
        window.NotificationsPane.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeFalse("it goes back to the editor");
        window.NotificationsPane.Buttons[0].SetFocus();
        window.NotificationsPane.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeFalse("the button's own");
        window.Tabs.FocusCurrent();
        window.NotificationsPane.HandleKey(KeyCode.Delete, KeyModifiers.None).Should().BeFalse("the editor's");
        window.Notifications.For(window).Should().ContainSingle();
    });

    [Fact]
    public Task DeleteDismissesAndSelectsTheNextOneThenSaysWhenNoneIsLeft() => WithWindow(async (window, announcer) => {
        Post(window, "One.");
        Post(window, "Two.");
        Post(window, "Three.");
        var list = await OpenPage(window);
        KeyPresser.PressKey(list.NativeHandle, KeyPresser.DownArrow);
        announcer.Clear();

        Press(window, KeyCode.Delete);
        Sentences(window).Should().Equal("Three.", "One.");
        list.SelectedIndex.Should().Be(1, "the one after it");
        Press(window, KeyCode.Delete);
        list.SelectedIndex.Should().Be(0, "the last one has none after it");
        announcer.Messages.Should().BeEmpty("the list reads each itself");
        Press(window, KeyCode.Delete);

        announcer.Messages.Should().Equal("There are no notifications.");
        list.HasFocus.Should().BeTrue();
        window.GetStatusText(StatusBarField.Notifications).Should().BeEmpty();
    });

    [Fact]
    public Task TheDismissButtonGivesTheFocusToTheListOnTheNextOne() => WithWindow(async (window, announcer) => {
        Post(window, "One.");
        Post(window, "Two.");
        var list = await OpenPage(window);
        var dismiss = window.NotificationsPane.Buttons[^2];
        dismiss.SetFocus();
        announcer.Clear();

        ButtonClicker.Click(window.NotificationsPane, dismiss);

        Sentences(window).Should().Equal("One.");
        list.HasFocus.Should().BeTrue();
        list.SelectedIndex.Should().Be(0);
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task ClearAllDismissesEveryOneAndSaysSo() => WithWindow(async (window, announcer) => {
        Post(window, "One.");
        Post(window, "Two.");
        var list = await OpenPage(window);
        var clearAll = window.NotificationsPane.Buttons[^1];
        clearAll.SetFocus();
        announcer.Clear();

        ButtonClicker.Click(window.NotificationsPane, clearAll);

        list.Items.Should().BeEmpty();
        list.HasFocus.Should().BeTrue("a disabled button can't keep it");
        clearAll.IsEnabled.Should().BeFalse();
        announcer.Messages.Should().Equal("There are no notifications.");
    });

    [Fact]
    public Task TheContextMenuHoldsTheSameCommands() => WithWindow(async (window, _) => {
        var ran = 0;
        Post(window, "An update is ready.", new NotificationAction("&Install", () => ran++), new NotificationAction("&Skip", () => { }));
        var list = await OpenPage(window);

        using (var menu = window.NotificationsPane.BuildMenu()) {
            menu.Items.Select(item => item.IsSeparator ? "-" : item.Label)
                .Should().Equal("&Install\tEnter", "&Skip", "-", "&Dismiss\tDelete", "&Clear All");
        }

        var reading = PopupMenuCloser.ReadAndPressWhenShown('I', TimeSpan.FromSeconds(3));
        KeyPresser.OpenContextMenuFromTheKeyboard(list.NativeHandle);
        var (role, items) = (await reading)!.Value;

        role.Should().Be(MsaaReader.RoleMenuPopup);
        items.Should().HaveCount(5);
        items.Where(item => item.Role == MsaaReader.RoleMenuItem).Should().HaveCount(4).And.OnlyContain(item => item.IsEnabled);
        ran.Should().Be(1);
        list.Items.Should().BeEmpty();
    });

    [Fact]
    public Task ADoubleClickRunsTheFirstAction() => WithWindow(async (window, _) => {
        // WinUser.h: LBN_DBLCLK.
        const int DoubleClicked = 2;
        List<string> done = [];
        Post(window, "Old.", new NotificationAction("&One", () => done.Add("one")), new NotificationAction("&Two", () => done.Add("two")));
        Post(window, "New.", new NotificationAction("&Three", () => done.Add("three")));
        var list = await OpenPage(window);
        KeyPresser.PressKey(list.NativeHandle, KeyPresser.DownArrow);
        // wxWidgets takes no double click away from an item, looking where the pointer was as the message came: the
        // window goes there, since a test never moves the pointer.
        var pointer = NativeMethods.GetMessagePos();
        var item = list.ClientToScreen(new Point(20, TopOf(list, 1)));
        var place = window.Position;
        window.Position = new Point(place.X + (short)pointer - item.X, place.Y + (short)(pointer >> 16) - item.Y);

        ButtonClicker.Notify(window.NotificationsPane, list, DoubleClicked);

        done.Should().Equal("one");
        Sentences(window).Should().Equal("New.");
    });

    // The menu is about the item under the pointer, not the one selected before.
    [Fact]
    public Task ARightClickSelectsTheItemItsOnAndItsMenuDismissesThatOne() => WithWindow(async (window, _) => {
        // WinUser.h: WM_RBUTTONDOWN, WM_RBUTTONUP, MK_RBUTTON.
        const int RightButtonDown = 0x0204;
        const int RightButtonUp = 0x0205;
        const int RightButton = 0x0002;
        Post(window, "Old.");
        Post(window, "New.");
        var list = await OpenPage(window);
        list.SelectedIndex.Should().Be(0);
        var y = TopOf(list, 1);

        var reading = PopupMenuCloser.ReadAndPressWhenShown('D', TimeSpan.FromSeconds(3));
        InteropMethods.SendMessage(list.NativeHandle, RightButtonDown, RightButton, (y << 16) | 20);
        InteropMethods.SendMessage(list.NativeHandle, RightButtonUp, 0, (y << 16) | 20);

        (await reading).Should().NotBeNull();
        Sentences(window).Should().Equal("New.");
    });

    // Each window is made active by Windows' own message, never brought to the front.
    [Fact]
    public Task WhatConcernsEveryWindowIsAnnouncedInTheOneActiveLast() => WithWindow((window, announcer) => {
        CapturingAnnouncer otherAnnouncer = new();
        var other = MainWindowBuilder.Build(otherAnnouncer, notifications: window.Notifications);
        try {
            MainWindowBuilder.ShowInBackground(other);
            otherAnnouncer.Clear();

            Activate(window);
            Post(window, "First.");
            Activate(other);
            Post(window, "Second.");

            announcer.Messages.Should().Equal("First.");
            otherAnnouncer.Messages.Should().Equal("Second.");
        } finally {
            other.Destroy();
        }

        static void Activate(MainWindow window) =>
            InteropMethods.SendMessage(window.NativeHandle, Win32Messages.WmActivate, Win32Messages.Activated, 0);
    });

    [Fact]
    public Task PostingWithTheFocusInTheEditorIsToldOnceAndMovesNothing() => WithWindow(async (window, announcer) => {
        window.ShowText("one two three", "a.txt");
        window.Editor.Select(4..7);
        await Task.Delay(QuietPeriod);
        window.GetStatusText(StatusBarField.Notifications).Should().BeEmpty();
        using WinEventRecorder recorder = new(window.Editor.NativeHandle);

        Post(window, "One.");
        window.GetStatusText(StatusBarField.Notifications).Should().Be("1 notification");
        Post(window, "Two.");
        await Task.Delay(QuietPeriod);

        announcer.Messages.Should().Equal("One.", "Two.");
        window.GetStatusText(StatusBarField.Notifications).Should().Be("2 notifications");
        window.PanelSplitter.IsPaneShown.Should().BeFalse("the page never shows by itself");
        Window.FindFocus().Should().BeSameAs(window.Editor);
        window.Editor.SelectedText.Should().Be("two");
        recorder.Announced.Should().BeEmpty("the editor says nothing");
    });

    // The list box moves its selection along with its item, and says nothing of it but that an item came.
    [Fact]
    public Task PostingWithTheFocusInTheListIsToldOnceAndLeavesTheSameOneSelected() => WithWindow(async (window, announcer) => {
        var selected = Post(window, "One.", new NotificationAction("&Act", () => { }));
        var list = await OpenPage(window);
        await Task.Delay(QuietPeriod);
        announcer.Clear();
        using WinEventRecorder recorder = new(list.NativeHandle);

        Post(window, "Two.");
        await Task.Delay(QuietPeriod);

        announcer.Messages.Should().Equal("Two.");
        list.HasFocus.Should().BeTrue();
        window.NotificationsPane.Selected.Should().BeSameAs(selected);
        ButtonLabels(window).Should().StartWith("&Act");
        ReadByAList(recorder).Should().BeEmpty("the selection stays (all events: {0})", String.Join(", ", recorder.Events));

        // The recorder hears the list: its silence above means something.
        KeyPresser.PressKey(list.NativeHandle, KeyPresser.UpArrow);
        await Gui.WaitUntil(() => ReadByAList(recorder).Any());
    });

    [Fact]
    public Task PostingWithTheFocusOnAButtonLeavesItThere() => WithWindow(async (window, announcer) => {
        Post(window, "One.", new NotificationAction("&Act", () => { }));
        await OpenPage(window);
        var button = window.NotificationsPane.Buttons[0];
        button.SetFocus();
        announcer.Clear();

        Post(window, "Two.");

        announcer.Messages.Should().Equal("Two.");
        button.HasFocus.Should().BeTrue();
        button.IsShown.Should().BeTrue();
    });

    // The list moves to it: the screen reader reads it there, so an announcement would be the second.
    [Fact]
    public Task ReplacingTheSelectedOneInTheFocusedListIsReadThereAlone() => WithWindow(async (window, announcer) => {
        window.Notifications.Post(new Notification { Message = "Retrying.", Key = "ubuntu" });
        Post(window, "Other.");
        var list = await OpenPage(window);
        KeyPresser.PressKey(list.NativeHandle, KeyPresser.DownArrow);
        await Task.Delay(QuietPeriod);
        announcer.Clear();
        using WinEventRecorder recorder = new(list.NativeHandle);

        window.Notifications.Post(new Notification { Message = "Reconnected.", Key = "ubuntu" });
        await Task.Delay(QuietPeriod);

        Sentences(window).Should().Equal("Reconnected.", "Other.");
        window.NotificationsPane.Selected!.Message.Should().Be("Reconnected.");
        announcer.Messages.Should().BeEmpty();
        ReadByAList(recorder).Where(recorded => recorded.EventType == WinEvent.ObjectFocus).Should().ContainSingle();

        // Anywhere else, it's announced.
        window.Tabs.FocusCurrent();
        window.Notifications.Post(new Notification { Message = "Lost again.", Key = "ubuntu" });
        announcer.Messages.Should().Equal("Lost again.");
    });

    [Fact]
    public Task TheFirstOneInTheFocusedEmptyListIsReadThereAlone() => WithWindow(async (window, announcer) => {
        var list = await OpenPage(window);
        announcer.Clear();

        Post(window, "First.");

        list.SelectedIndex.Should().Be(0);
        announcer.Messages.Should().BeEmpty("the list reads it as it selects it");
    });

    [Fact]
    public Task PostingUnderADialogIsToldOnceAndLeavesTheDialogTheFocus() => WithWindow(async (window, announcer) => {
        await OpenPage(window);
        announcer.Clear();
        using Dialog dialog = new(window, "Test");
        TextCtrl field = new(dialog);
        dialog.ShowWithoutActivating();
        field.SetFocus();

        Post(window, "One.");

        announcer.Messages.Should().Equal("One.");
        field.HasFocus.Should().BeTrue();
        window.GetStatusText(StatusBarField.Notifications).Should().Be("1 notification");
    });

    [Fact]
    public Task AWindowsNotificationShowsOnlyInThatWindow() => WithWindow((window, announcer) => {
        CapturingAnnouncer otherAnnouncer = new();
        var other = MainWindowBuilder.Build(otherAnnouncer, notifications: window.Notifications);
        try {
            window.Notifications.Post(new Notification { Message = "Own.", Window = window });
            Post(window, "Shared.");

            window.GetStatusText(StatusBarField.Notifications).Should().Be("2 notifications");
            other.GetStatusText(StatusBarField.Notifications).Should().Be("1 notification");
            other.NotificationsPane.Build();
            other.NotificationsPane.List!.Items.Should().ContainSingle().Which.Should().StartWith("Shared.");
            announcer.Messages.Should().BeEmpty();
            otherAnnouncer.Messages.Should().Equal(["Own.", "Shared."], "it opened last, and none was active since");
        } finally {
            other.Destroy();
        }
    });

    /// <summary>A place in the item at <paramref name="index"/>, from the top of the list, near the item's own top.</summary>
    private static int TopOf(ListBox list, int index) =>
        Enumerable.Range(0, list.ClientSize.Height).First(y => list.HitTest(new Point(20, y)) == index) + 2;

    /// <summary>The events that make a screen reader read an item of the list: it took the focus, or was selected.</summary>
    private static IEnumerable<RecordedWinEvent> ReadByAList(WinEventRecorder recorder) =>
        recorder.Events.Where(recorded => recorded.EventType is WinEvent.ObjectFocus or WinEvent.ObjectSelection);
}
