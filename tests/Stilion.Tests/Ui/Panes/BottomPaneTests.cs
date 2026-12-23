using AwesomeAssertions;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// The bottom pane, with pages of the tests' own: hidden at first, and never shown with no page; View,
/// Panel (Ctrl+J) showing it with the focus in its page's first control, and hiding it; F6 and Shift+F6
/// through it, Escape back to the editor, its tabs from the keyboard; View, Taller Panel and Shorter
/// Panel (Ctrl+K Up and Ctrl+K Down) moving its sash; what the session keeps of it; and nothing of it
/// heard in the editor.
/// </summary>
/// <remarks>The windows are shown in the background, never activated, as in <see cref="PaneNavigatorTests"/>.</remarks>
public sealed class BottomPaneTests {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>
    /// Adds a page named <paramref name="name"/> to <paramref name="pane"/>: a list, its first control,
    /// labeled with the page's name in capitals, then a button. Returns the list.
    /// </summary>
    private static ListBox AddPage(BottomPane pane, string name) {
        Panel page = new(pane);
        var label = name.ToUpperInvariant();
        StaticText text = new(page, label);
        ListBox list = new(page) { AccessibleName = label };
        list.Items.Add("one");
        Button button = new(page, "&Button");
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(text);
        sizer.Add(list, new SizerFlags(1).Expand());
        sizer.Add(button);
        page.Sizer = sizer;
        pane.Add(new BottomPanePage(name, label, page, list.SetFocus));
        return list;
    }

    /// <summary>
    /// Shows a main window with a page for each of <paramref name="pages"/> in its bottom pane, the
    /// focus in its editor; runs <paramref name="body"/> with the pages' lists; and destroys the window.
    /// </summary>
    private static Task WithWindow(
        Func<MainWindow, CapturingAnnouncer, IReadOnlyList<ListBox>, Task> body,
        params string[] pages
    ) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        window.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
        try {
            List<ListBox> lists = [.. pages.Select(name => AddPage(window.BottomPane, name))];
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
            announcer.Clear();
            await body(window, announcer, lists);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task ItIsHiddenAtFirstAndF6SkipsIt() => WithWindow((window, announcer, _) => {
        window.PanelSplitter.IsPaneShown.Should().BeFalse();
        window.BottomPane.IsShown.Should().BeFalse();
        window.PanelSplitter.PaneHeight.Should().BeNull("it was never shown");
        window.PanelSplitter.PanePercentage.Should().Be(0);
        window.Commands.Find(CommandId.Panel)!.IsChecked!().Should().BeFalse();

        window.Commands.Run(CommandId.NextPane);

        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().Equal("No other pane is shown.");
        return Task.CompletedTask;
    }, "first");

    [Fact]
    public Task WithNoPageViewPanelSaysItsEmptyAndTheFocusStays() => WithWindow(async (window, announcer, _) => {
        await KeyPresser.PostWithControl(window.Editor.NativeHandle, 'J', () => announcer.Messages.Count > 0);

        announcer.Messages.Should().Equal("The panel is empty.");
        window.PanelSplitter.IsPaneShown.Should().BeFalse();
        Window.FindFocus().Should().BeSameAs(window.Editor);
        window.BottomPane.Current.Should().BeNull();
        window.BottomPane.FocusCurrent();
        Window.FindFocus().Should().BeSameAs(window.Editor);
    });

    [Fact]
    public Task CtrlJShowsItWithTheFocusInThePagesFirstControlWhichTheScreenReaderNames() => WithWindow(async (window, announcer, lists) => {
        await KeyPresser.PostWithControl(window.Editor.NativeHandle, 'J', () => Window.FindFocus() == lists[0]);

        window.PanelSplitter.IsPaneShown.Should().BeTrue();
        window.Commands.Find(CommandId.Panel)!.IsChecked!().Should().BeTrue();
        var list = AccessibilityInfo.Of(lists[0]);
        list.Role.Should().Be(AccessibleRole.List, list.ToString());
        list.Name.Should().Be("FIRST");
        announcer.Messages.Should().BeEmpty("the screen reader names what took the focus itself");
        window.PanelSplitter.PanePercentage.Should().BeInRange(31, 34, "it takes a third of the window at first");
        window.BottomPane.Size.Height.Should().Be(window.FromDip(window.PanelSplitter.PaneHeight!.Value));
    }, "first");

    [Fact]
    public Task TogglingItWhileItHasTheFocusHidesItAndMovesTheFocusToTheEditor() => WithWindow(async (window, announcer, lists) => {
        window.Commands.Run(CommandId.Panel).Should().BeTrue();
        await Gui.WaitUntil(() => Window.FindFocus() == lists[0]);

        await KeyPresser.PostWithControl(lists[0].NativeHandle, 'J', () => !window.PanelSplitter.IsPaneShown);

        window.BottomPane.IsShown.Should().BeFalse();
        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().Equal("The panel is hidden.");
    }, "first");

    [Fact]
    public Task TogglingItFromItsTabsMovesTheFocusToTheEditorToo() => WithWindow((window, _, _) => {
        window.Commands.Run(CommandId.Panel);
        FocusTabs(window);

        window.Commands.Run(CommandId.Panel);

        window.PanelSplitter.IsPaneShown.Should().BeFalse();
        Window.FindFocus().Should().BeSameAs(window.Editor);
        return Task.CompletedTask;
    }, "first");

    [Fact]
    public Task TogglingItFromTheEditorHidesItAndTheFocusStays() => WithWindow((window, announcer, _) => {
        window.Commands.Run(CommandId.Panel);
        window.Tabs.FocusCurrent();

        window.Commands.Run(CommandId.Panel);

        window.PanelSplitter.IsPaneShown.Should().BeFalse("as VS Code's Ctrl+J, wherever the focus is");
        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().Equal("The panel is hidden.");
        return Task.CompletedTask;
    }, "first");

    [Fact]
    public Task F6AndShiftF6GoThroughItAfterTheEditor() => WithWindow(async (window, announcer, lists) => {
        window.PanelSplitter.ShowPane();
        window.Splitter.ShowSideBar();
        var tree = window.Explorer.Tree;

        await KeyPresser.Post(window.Editor.NativeHandle, KeyPresser.F6, () => Window.FindFocus() == lists[0]);
        await KeyPresser.Post(lists[0].NativeHandle, KeyPresser.F6, () => Window.FindFocus() == tree);
        await KeyPresser.PostWithShift(tree.NativeHandle, KeyPresser.F6, () => Window.FindFocus() == lists[0]);
        await KeyPresser.PostWithShift(lists[0].NativeHandle, KeyPresser.F6, () => Window.FindFocus() == window.Editor);

        announcer.Messages.Should().BeEmpty("the screen reader names each pane itself");
    }, "first");

    [Fact]
    public Task F6LandsOnTheCurrentPagesFirstControlWhereverTheFocusWasInIt() => WithWindow((window, _, lists) => {
        window.PanelSplitter.ShowPane();
        window.BottomPane.Select("second").Should().BeTrue();
        // The page's last control had the focus last.
        window.BottomPane.Current!.Window.Children.OfType<Button>().Single().SetFocus();
        window.Tabs.FocusCurrent();

        window.Commands.Run(CommandId.NextPane);

        Window.FindFocus().Should().BeSameAs(lists[1]);
        return Task.CompletedTask;
    }, "first", "second");

    [Fact]
    public Task EscapeInItReturnsToTheEditorAndHidesNothing() => WithWindow(async (window, announcer, lists) => {
        window.Commands.Run(CommandId.Panel);
        await Gui.WaitUntil(() => Window.FindFocus() == lists[0]);

        await KeyPresser.Post(lists[0].NativeHandle, KeyPresser.Escape, () => Window.FindFocus() == window.Editor);

        FocusTabs(window);
        await KeyPresser.Post(window.BottomPane.NativeHandle, KeyPresser.Escape, () => Window.FindFocus() == window.Editor);
        window.PanelSplitter.IsPaneShown.Should().BeTrue();
        announcer.Messages.Should().BeEmpty();
    }, "first");

    // Every page can be reached with the keyboard, before any has a shortcut of its own.
    [Fact]
    public Task ShiftTabGoesToTheTabsWhereTheArrowsChangeThePage() => WithWindow(async (window, _, lists) => {
        var pane = window.BottomPane;
        window.Commands.Run(CommandId.Panel);
        await Gui.WaitUntil(() => Window.FindFocus() == lists[0]);

        await KeyPresser.PostWithShift(lists[0].NativeHandle, KeyPresser.Tab, () => Window.FindFocus() == pane);
        await KeyPresser.Post(pane.NativeHandle, KeyPresser.Right, () => pane.Current?.Name == "second");
        Window.FindFocus().Should().BeSameAs(pane, "the arrows go on through the tabs");
        await KeyPresser.Post(pane.NativeHandle, KeyPresser.Tab, () => Window.FindFocus() == lists[1]);
    }, "first", "second");

    [Fact]
    public Task TallerAndShorterPanelMoveTheSashByATenthOfTheWindowAndSayTheShare() => WithWindow((window, announcer, _) => {
        var splitter = window.PanelSplitter;
        splitter.ShowPane();
        var tenth = splitter.ClientSize.Height / 10;
        var sash = splitter.SashPosition;
        var height = window.BottomPane.Size.Height;

        window.Commands.Run(CommandId.TallerPanel).Should().BeTrue();

        splitter.SashPosition.Should().Be(sash - tenth, "the sash is at the panel's top: up is taller");
        window.BottomPane.Size.Height.Should().Be(height + tenth);
        announcer.Messages.Should().Equal($"The panel takes {splitter.PanePercentage}% of the window.");
        splitter.PanePercentage.Should().BeInRange(41, 44);

        announcer.Clear();
        window.Commands.Run(CommandId.ShorterPanel).Should().BeTrue();

        splitter.SashPosition.Should().Be(sash);
        window.BottomPane.Size.Height.Should().Be(height);
        announcer.Messages.Should().Equal($"The panel takes {splitter.PanePercentage}% of the window.");
        Window.FindFocus().Should().BeSameAs(window.Editor, "the focus stays where it was");
        return Task.CompletedTask;
    }, "first");

    // Given to the chord handler as CharHook gives them, as in PaneNavigatorTests.
    [Fact]
    public Task CtrlKUpAndCtrlKDownMoveTheSashFromTheKeyboard() => WithWindow((window, announcer, _) => {
        var splitter = window.PanelSplitter;
        splitter.ShowPane();
        var before = splitter.SashPosition;

        window.Chords.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.Chords.HandleKey(KeyCode.Up, KeyModifiers.None).Should().BeTrue();
        splitter.SashPosition.Should().BeLessThan(before);
        window.Chords.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.Chords.HandleKey(KeyCode.Down, KeyModifiers.None).Should().BeTrue();
        splitter.SashPosition.Should().Be(before);

        announcer.Messages.Should().HaveCount(4, "each chord's first key says the second is awaited, and each chord says the share");
        return Task.CompletedTask;
    }, "first");

    [Fact]
    public Task TheSashStopsAtEachPanesShortestAndSaysSo() => WithWindow((window, announcer, _) => {
        var splitter = window.PanelSplitter;
        splitter.ShowPane();
        var shortest = splitter.FromDip(BottomPaneSplitter.MinimumPaneHeight);

        for (var press = 0; press < 10; press++) {
            window.Commands.Run(CommandId.ShorterPanel);
        }

        window.BottomPane.Size.Height.Should().Be(shortest);
        announcer.Messages[^1].Should().Be("The panel can't get any shorter.");

        announcer.Clear();
        for (var press = 0; press < 12; press++) {
            window.Commands.Run(CommandId.TallerPanel);
        }

        window.Tabs.Size.Height.Should().Be(shortest, "the editor keeps its shortest too");
        announcer.Messages[^1].Should().Be("The panel can't get any taller.");
        return Task.CompletedTask;
    }, "first");

    [Fact]
    public Task TallerAndShorterPanelAreRefusedWhileItIsHidden() => WithWindow((window, announcer, _) => {
        window.Commands.Run(CommandId.TallerPanel).Should().BeFalse();
        window.Commands.Run(CommandId.ShorterPanel).Should().BeFalse();

        announcer.Messages.Should().Equal("The panel is hidden.", "The panel is hidden.");
        window.PanelSplitter.PaneHeight.Should().BeNull();
        return Task.CompletedTask;
    }, "first");

    [Fact]
    public Task ItKeepsItsHeightWhileHiddenAndAsTheWindowIsResizedOrMinimized() => WithWindow((window, _, _) => {
        var splitter = window.PanelSplitter;
        splitter.ShowPane();
        splitter.PaneHeight = 150;
        splitter.PaneHeight.Should().Be(150);
        window.BottomPane.Size.Height.Should().Be(window.FromDip(150));

        window.Size = window.FromDip(new Size(900, 700));
        splitter.PaneHeight.Should().Be(150, "the editor takes what the window gains");
        window.Size = window.FromDip(WindowSize);
        splitter.PaneHeight.Should().Be(150);

        window.Commands.Run(CommandId.Panel);
        splitter.PaneHeight.Should().Be(150, "a hidden panel keeps its height");
        window.Commands.Run(CommandId.Panel);
        splitter.PaneHeight.Should().Be(150);

        window.IsMinimized = true;
        window.CaptureState(null, _ => null).BottomPaneHeight.Should().Be(150, "the session of a minimized window keeps it");
        FluentActions.Invoking(() => splitter.PaneHeight = 0).Should().Throw<ArgumentOutOfRangeException>();
        return Task.CompletedTask;
    }, "first");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheSessionKeepsItsVisibilityHeightAndPage(bool isShown) => Gui.Run(async () => {
        WindowState kept;
        var first = MainWindowBuilder.Build();
        try {
            AddPage(first.BottomPane, "first");
            AddPage(first.BottomPane, "second");
            first.Size = first.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(first);
            first.PanelSplitter.ShowPane();
            first.PanelSplitter.PaneHeight = 170;
            first.BottomPane.Select("second");
            if (!isShown) {
                first.PanelSplitter.HidePane();
            }

            kept = first.CaptureState(null, _ => null);
            kept.BottomPaneVisible.Should().Be(isShown);
            kept.BottomPaneHeight.Should().Be(170);
            kept.BottomPanePage.Should().Be("second");
        } finally {
            first.Destroy();
        }

        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            AddPage(window.BottomPane, "first");
            AddPage(window.BottomPane, "second");

            // Before the window is shown, as at startup.
            await window.RestoreAsync(kept);
            MainWindowBuilder.ShowInBackground(window);
            await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);

            window.PanelSplitter.IsPaneShown.Should().Be(isShown);
            window.PanelSplitter.PaneHeight.Should().Be(170);
            window.BottomPane.Current!.Name.Should().Be("second");
            if (isShown) {
                window.BottomPane.Size.Height.Should().Be(window.FromDip(170));
            }

            announcer.Messages.Should().BeEmpty();
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task AHeightTallerThanTheWindowLeavesTheEditorItsShortest() => WithWindow(async (window, _, _) => {
        await window.RestoreAsync(new WindowState { BottomPaneVisible = true, BottomPaneHeight = 5000 });

        window.PanelSplitter.IsPaneShown.Should().BeTrue();
        window.Tabs.Size.Height.Should().Be(window.FromDip(BottomPaneSplitter.MinimumPaneHeight));
    }, "first");

    [Fact]
    public Task RestoringItShownLeavesTheFocusInTheEditor() => WithWindow(async (window, announcer, _) => {
        await window.RestoreAsync(new WindowState {
            BottomPaneVisible = true,
            BottomPanePage = "gone",
            Tabs = [new TabState { UntitledName = "Untitled 1" }],
            ActiveTab = 0,
        });

        window.PanelSplitter.IsPaneShown.Should().BeTrue();
        window.BottomPane.Current!.Name.Should().Be("first", "a page no longer there leaves the first current");
        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().BeEmpty();
    }, "first", "second");

    [Fact]
    public Task ASessionWithItShownLeavesItHiddenWithNoPage() => WithWindow(async (window, _, _) => {
        await window.RestoreAsync(new WindowState { BottomPaneVisible = true, BottomPaneHeight = 180, BottomPanePage = "first" });

        window.PanelSplitter.IsPaneShown.Should().BeFalse("nothing in it could take the focus");
        window.PanelSplitter.PaneHeight.Should().Be(180);
    });

    [Fact]
    public Task ShowingHidingAndResizingItIsSilentInTheEditor() => WithWindow(async (window, _, _) => {
        window.ShowText(String.Join("\n", Enumerable.Range(1, 200).Select(line => $"int x{line} = {line};")), "a.cs");
        await Gui.WaitUntil(() => window.Coloring.IsFullyTokenized);
        using WinEventRecorder recorder = new(window.Editor.NativeHandle);

        window.PanelSplitter.ShowPane();
        window.Commands.Run(CommandId.TallerPanel);
        window.Commands.Run(CommandId.ShorterPanel);
        window.BottomPane.Select("second");
        window.Commands.Run(CommandId.Panel);
        await Gui.WaitUntil(() => window.Coloring.IsFullyTokenized);
        await Task.Delay(200);

        // The caret goes to the pane's list and back, and the scroll bar's range follows the height.
        recorder.Announced.Where(recorded => !IsCaretMove(recorded) && !IsScrollBarChange(recorded))
            .Should().BeEmpty("the text and its selection stay as they were (all events: {0})",
                String.Join(", ", recorder.Events.Take(20)));
        Window.FindFocus().Should().BeSameAs(window.Editor);

        // The recorder hears the editor: its silence above means something.
        recorder.Clear();
        window.Editor.WriteText("x");
        await Gui.WaitUntil(() => recorder.Announced.Any(recorded => !IsCaretMove(recorded) && !IsScrollBarChange(recorded)));
    }, "first", "second");

    private static bool IsCaretMove(RecordedWinEvent recorded) =>
        recorded.EventType == WinEvent.ObjectLocationChange && recorded.ObjectId == ObjectId.Caret;

    /// <summary>A scroll bar's value changing (<c>OBJID_VSCROLL</c>, -5, or <c>OBJID_HSCROLL</c>, -6).</summary>
    private static bool IsScrollBarChange(RecordedWinEvent recorded) =>
        recorded.EventType == WinEvent.ObjectValueChange && recorded.ObjectId is -5 or -6;

    [Fact]
    public Task RefusesAPageWithNoNameOrATakenOne() => WithWindow((window, _, _) => {
        FluentActions.Invoking(() => AddPage(window.BottomPane, "first")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => AddPage(window.BottomPane, " ")).Should().Throw<ArgumentException>();
        window.BottomPane.Select("other").Should().BeFalse();
        window.BottomPane.Current!.Name.Should().Be("first");
        return Task.CompletedTask;
    }, "first");

    /// <summary>Gives the focus to the bottom pane's tabs, as Shift+Tab from its page's first control does.</summary>
    private static void FocusTabs(MainWindow window) {
        window.BottomPane.SetFocus();
        Window.FindFocus().Should().BeSameAs(window.BottomPane);
    }
}
