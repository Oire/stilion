using AwesomeAssertions;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Ui.Panes;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Moving between the main window's panes and sizing them: F6 and Shift+F6 through the panes shown,
/// each combination of them, the focused control's MSAA role and name, which the screen reader
/// says; Escape back to the editor; View, Explorer hiding the explorer and the focus going to the
/// editor; and View, Wider Side Bar and Narrower Side Bar (Ctrl+K Right and Ctrl+K Left) moving the
/// splitter's sash, Ctrl+Alt with an arrow doing nothing.
/// </summary>
/// <remarks>
/// The windows are shown in the background, never activated; keys are posted to them through the
/// GUI thread's message loop, which gives them to the frame's accelerators and <c>CharHook</c>.
/// </remarks>
public sealed class PaneNavigatorTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>The panes of the bare frame that stands in for the window, in F6's order.</summary>
    private static readonly string[] PaneNames = ["Explorer", "Editor", "Bottom"];

    /// <summary>A folder of this test class's own, opened in the explorer.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(PaneNavigatorTests),
        Guid.NewGuid().ToString("N")
    );

    public PaneNavigatorTests() {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), "a\n");
    }

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Shows a main window at a fixed size in the background, with the folder open in its explorer
    /// when <paramref name="openFolder"/>, and the focus in its editor; runs <paramref name="body"/>;
    /// and destroys the window.
    /// </summary>
    private Task WithWindow(Func<MainWindow, CapturingAnnouncer, Task> body, bool openFolder = true) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        window.RecycleBin = new RecordingRecycleBin();
        window.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            if (openFolder) {
                (await window.OpenFolderAsync(folder)).Should().BeTrue();
            }

            window.Tabs.FocusCurrent();
            await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
            announcer.Clear();
            await body(window, announcer);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task F6GoesFromTheEditorToTheExplorerAndBackEachNamedForTheScreenReader() => WithWindow(async (window, announcer) => {
        var tree = window.Explorer.Tree;

        await KeyPresser.Post(window.Editor.NativeHandle, KeyPresser.F6, () => Window.FindFocus() == tree);
        var explorer = AccessibilityInfo.Of(tree);
        explorer.Role.Should().Be(AccessibleRole.Outline, explorer.ToString());
        explorer.Name.Should().Be("Explorer", "the screen reader says the pane's name as the focus comes");

        await KeyPresser.Post(tree.NativeHandle, KeyPresser.F6, () => Window.FindFocus() == window.Editor);
        var editor = MsaaReader.Read(window.Editor.NativeHandle, ObjectId.Client);
        editor.Role.Should().Be(MsaaReader.RoleText);
        editor.Name.Should().Be("Untitled 1", "the screen reader says the document's name as the focus comes");

        announcer.Messages.Should().BeEmpty("the screen reader names each pane itself");
        window.Commands.Find(CommandId.NextPane)!.Shortcut.Should().Be("F6");
    });

    [Fact]
    public Task ShiftF6GoesTheOtherWay() => WithWindow(async (window, announcer) => {
        var tree = window.Explorer.Tree;

        await KeyPresser.PostWithShift(window.Editor.NativeHandle, KeyPresser.F6, () => Window.FindFocus() == tree);
        await KeyPresser.PostWithShift(tree.NativeHandle, KeyPresser.F6, () => Window.FindFocus() == window.Editor);

        announcer.Messages.Should().BeEmpty();
        window.Commands.Find(CommandId.PreviousPane)!.Shortcut.Should().Be("Shift+F6");
    });

    [Fact]
    public Task F6WithNoFolderOpenSaysThereIsNoOtherPane() => WithWindow(async (window, announcer) => {
        window.Explorer.IsShown.Should().BeFalse();

        await KeyPresser.Post(window.Editor.NativeHandle, KeyPresser.F6, () => announcer.Messages.Count > 0);

        announcer.Messages.Should().Equal("No other pane is shown.");
        Window.FindFocus().Should().BeSameAs(window.Editor);
        window.Commands.Run(CommandId.PreviousPane).Should().BeTrue();
        announcer.Messages.Should().Equal("No other pane is shown.", "No other pane is shown.");
        Window.FindFocus().Should().BeSameAs(window.Editor);
    }, openFolder: false);

    [Fact]
    public Task F6SkipsTheExplorerOnceItsHidden() => WithWindow(async (window, announcer) => {
        window.Explorer.Tree.SetFocus();
        window.Commands.Run(CommandId.Explorer).Should().BeTrue();
        window.Splitter.IsPaneShown.Should().BeFalse();
        announcer.Clear();

        window.Commands.Run(CommandId.NextPane).Should().BeTrue();

        announcer.Messages.Should().Equal("No other pane is shown.");
        Window.FindFocus().Should().BeSameAs(window.Editor);
    });

    [Fact]
    public Task F6GoesToTheEmptyAreaWithNoDocumentOpen() => WithWindow(async (window, _) => {
        await window.Tabs.CloseAsync(window.Page);
        window.Explorer.Tree.SetFocus();

        window.Commands.Run(CommandId.NextPane).Should().BeTrue();

        await Gui.WaitUntil(() => Window.FindFocus() == window.Tabs.EmptyArea);
        AccessibilityInfo.Of(window.Tabs.EmptyArea).Name.Should().Be(window.Tabs.EmptyMessage, "the screen reader reads what it says");
    });

    [Fact]
    public Task EscapeInTheExplorerReturnsToTheEditor() => WithWindow(async (window, announcer) => {
        var tree = window.Explorer.Tree;
        tree.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == tree);

        await KeyPresser.Post(tree.NativeHandle, KeyPresser.Escape, () => Window.FindFocus() == window.Editor);

        window.Splitter.IsPaneShown.Should().BeTrue("Escape moves the focus and hides nothing");
        announcer.Messages.Should().BeEmpty("the screen reader says the editor's name");
    });

    [Fact]
    public Task EscapeInTheEditorLeavesTheFocusThere() => WithWindow((window, announcer) => {
        window.Navigator.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeFalse("the editor has Escape");
        window.Explorer.Tree.SetFocus();
        window.Navigator.HandleKey(KeyCode.Escape, KeyModifiers.Shift).Should().BeFalse("Escape alone goes back");

        Window.FindFocus().Should().BeSameAs(window.Explorer.Tree);
        announcer.Messages.Should().BeEmpty();
        return Task.CompletedTask;
    });

    [Fact]
    public Task HidingTheExplorerWhileItHasTheFocusMovesTheFocusToTheEditorAndSaysSo() => WithWindow(async (window, announcer) => {
        var tree = window.Explorer.Tree;
        var explorer = window.Commands.Find(CommandId.Explorer)!;
        explorer.Kind.Should().Be(MenuItemKind.Check);
        explorer.IsChecked!().Should().BeTrue("the explorer is shown");
        tree.SetFocus();

        await KeyPresser.PostWithControlAndShift(tree.NativeHandle, 'E', () => !window.Splitter.IsPaneShown);

        window.Explorer.IsShown.Should().BeFalse();
        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().Equal("The explorer is hidden.");
        explorer.IsChecked().Should().BeFalse();
    });

    [Fact]
    public Task ViewExplorerFromTheEditorFocusesTheShownExplorerAndShowsAHiddenOne() => WithWindow(async (window, announcer) => {
        window.Commands.Run(CommandId.Explorer).Should().BeTrue();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Explorer.Tree);
        window.Splitter.IsPaneShown.Should().BeTrue("from the editor, it goes to the explorer");

        window.Commands.Run(CommandId.Explorer).Should().BeTrue();
        window.Splitter.IsPaneShown.Should().BeFalse("from the explorer, it hides it");

        window.Commands.Run(CommandId.Explorer).Should().BeTrue();
        window.Splitter.IsPaneShown.Should().BeTrue();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Explorer.Tree);
        announcer.Messages.Should().Equal("The explorer is hidden.");
    });

    [Fact]
    public Task OpeningAFolderShowsAHiddenExplorer() => WithWindow(async (window, _) => {
        window.Explorer.Tree.SetFocus();
        window.Commands.Run(CommandId.Explorer);
        window.Splitter.IsPaneShown.Should().BeFalse();

        (await window.OpenFolderAsync(folder)).Should().BeTrue();

        window.Splitter.IsPaneShown.Should().BeTrue();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Explorer.Tree);
    });

    [Fact]
    public Task TheExplorerTakesAQuarterOfTheWindowAtFirst() => WithWindow(async (window, _) => {
        await Gui.WaitUntil(() => window.Splitter.PanePercentage == 25);

        window.Splitter.Window1.Should().BeSameAs(window.Explorer);
        window.Splitter.Window2.Should().BeSameAs(window.PanelSplitter, "the editor's part holds the tabs and the bottom pane");
        window.PanelSplitter.Window1.Should().BeSameAs(window.Tabs);
        window.Splitter.SplitMode.Should().Be(SplitMode.Vertical);
    });

    [Fact]
    public Task WiderAndNarrowerSideBarMoveTheSashByATenthOfTheWindowAndSayTheShare() => WithWindow(async (window, announcer) => {
        var splitter = window.Splitter;
        await Gui.WaitUntil(() => splitter.PanePercentage == 25);
        var tenth = splitter.ClientSize.Width / 10;
        var before = splitter.SashPosition;

        window.Commands.Run(CommandId.WiderSideBar).Should().BeTrue();

        splitter.SashPosition.Should().Be(before + tenth);
        splitter.PanePercentage.Should().BeInRange(34, 36);
        announcer.Messages.Should().Equal($"The side bar takes {splitter.PanePercentage}% of the window.");
        splitter.PaneSize.Should().Be(splitter.ToDip(splitter.SashPosition));
        window.Explorer.Size.Width.Should().Be(splitter.SashPosition, "the explorer follows the sash");

        announcer.Clear();
        window.Commands.Run(CommandId.NarrowerSideBar).Should().BeTrue();

        splitter.SashPosition.Should().Be(before);
        announcer.Messages.Should().Equal($"The side bar takes {splitter.PanePercentage}% of the window.");
        window.Commands.Find(CommandId.WiderSideBar)!.Shortcut.Should().Be("Ctrl+K Right");
        window.Commands.Find(CommandId.NarrowerSideBar)!.Shortcut.Should().Be("Ctrl+K Left");
    });

    // The user's decision: chords, as Save All's, since some graphics drivers rotate the screen on
    // Ctrl+Alt with an arrow, and NVDA and JAWS move through tables with it. The keys go to the
    // window's chord handler as its CharHook gives them: wxWidgets raises no CharHook for a key posted
    // to a test's window, which is never the active one.
    [Fact]
    public Task CtrlKRightAndCtrlKLeftMoveTheSashFromTheKeyboard() => WithWindow(async (window, announcer) => {
        var splitter = window.Splitter;
        await Gui.WaitUntil(() => splitter.PanePercentage == 25);
        var before = splitter.SashPosition;

        window.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.Chords.Pending.Should().Be("Ctrl+K");
        window.HandleKey(KeyCode.Right, KeyModifiers.None).Should().BeTrue();
        splitter.SashPosition.Should().BeGreaterThan(before);
        window.Chords.Pending.Should().BeNull();
        window.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.HandleKey(KeyCode.Left, KeyModifiers.None).Should().BeTrue();
        splitter.SashPosition.Should().Be(before);

        announcer.Messages.Should().HaveCount(4, "each chord's first key says the second is awaited, and each chord says the share");
        announcer.Messages[0].Should().Be("Ctrl+K was pressed. Waiting for the second key.");
        announcer.Messages[^1].Should().Be($"The side bar takes {splitter.PanePercentage}% of the window.");
        Window.FindFocus().Should().BeSameAs(window.Editor, "the focus stays where it was");
        ItemLabel(window, CommandId.WiderSideBar).Should().Be("Wi&der Side Bar\tCtrl+K Right" + AppCommand.ChordEnd);
        ItemLabel(window, CommandId.NarrowerSideBar).Should().Be("&Narrower Side Bar\tCtrl+K Left" + AppCommand.ChordEnd);
    });

    [Fact]
    public Task CtrlAltRightAndCtrlAltLeftDoNothingInStilion() => WithWindow(async (window, announcer) => {
        var splitter = window.Splitter;
        await Gui.WaitUntil(() => splitter.PanePercentage == 25);
        var before = splitter.SashPosition;
        List<KeyCode> reached = [];
        window.Editor.KeyDown += (_, e) => {
            e.Skip();
            reached.Add(e.KeyCode);
        };

        // Each goes through the message loop, past the frame's accelerators, on to the editor: no
        // command takes it. Posted without the extended-key flag, the arrow is the keypad's to wxWidgets.
        var editor = window.Editor.NativeHandle;
        await KeyPresser.PostWithControlAndAlt(editor, KeyPresser.Right, () => reached.Contains(KeyCode.NumpadRight));
        await KeyPresser.PostWithControlAndAlt(editor, KeyPresser.Left, () => reached.Contains(KeyCode.NumpadLeft));
        window.HandleKey(KeyCode.Right, KeyModifiers.Control | KeyModifiers.Alt).Should().BeFalse("it starts no chord");

        splitter.SashPosition.Should().Be(before);
        announcer.Messages.Should().BeEmpty();
        string[] ctrlAltArrows = ["Ctrl+Alt+RIGHT", "Ctrl+Alt+LEFT", "Ctrl+Alt+UP", "Ctrl+Alt+DOWN"];
        window.Commands.Commands
            .SelectMany(command => command.ExtraShortcuts.Prepend(command.Shortcut ?? String.Empty))
            .Where(shortcut => shortcut.Length > 0)
            .SelectMany(shortcut => CommandCatalog.Normalize(shortcut).Split(' '))
            .Should().NotIntersectWith(ctrlAltArrows, "the catalog has no Ctrl+Alt with an arrow");
    });

    /// <summary>The menu item's text of the command <paramref name="id"/>.</summary>
    private static string ItemLabel(MainWindow window, CommandId id) => window.MenuBar!.FindItem((int)id)!.Label;

    [Fact]
    public Task TheSashStopsAtEachPanesNarrowestAndSaysSo() => WithWindow(async (window, announcer) => {
        var splitter = window.Splitter;
        await Gui.WaitUntil(() => splitter.PanePercentage == 25);
        var narrowest = splitter.FromDip(PaneSplitter.SmallestPane);

        for (var press = 0; press < 10; press++) {
            window.Commands.Run(CommandId.NarrowerSideBar);
        }

        splitter.SashPosition.Should().Be(narrowest);
        announcer.Messages[^1].Should().Be("The side bar can't get any narrower.");

        announcer.Clear();
        for (var press = 0; press < 12; press++) {
            window.Commands.Run(CommandId.WiderSideBar);
        }

        window.Tabs.Size.Width.Should().BeGreaterThanOrEqualTo(narrowest, "the editor keeps its narrowest too");
        announcer.Messages[^1].Should().Be("The side bar can't get any wider.");
        announcer.Messages.Should().Contain(message => message.StartsWith("The side bar takes ", StringComparison.Ordinal));
    });

    [Fact]
    public Task TheExplorerShowsAgainAsWideAsItWas() => WithWindow(async (window, _) => {
        var splitter = window.Splitter;
        await Gui.WaitUntil(() => splitter.PanePercentage == 25);
        window.Commands.Run(CommandId.WiderSideBar);
        var width = splitter.PaneSize;
        window.Explorer.Tree.SetFocus();

        window.Commands.Run(CommandId.Explorer);
        splitter.PaneSize.Should().Be(width, "a hidden side bar keeps its width");
        window.Commands.Run(CommandId.Explorer);

        await Gui.WaitUntil(() => splitter.IsPaneShown && splitter.PaneSize == width);
    });

    [Fact]
    public Task TheSideBarsWidthCanBeGivenForTheSession() => WithWindow(async (window, _) => {
        var splitter = window.Splitter;
        await Gui.WaitUntil(() => splitter.PanePercentage == 25);

        splitter.PaneSize = 300;

        splitter.SashPosition.Should().Be(splitter.FromDip(300));
        FluentActions.Invoking(() => splitter.PaneSize = 0).Should().Throw<ArgumentOutOfRangeException>();
    });

    [Fact]
    public Task WiderAndNarrowerSideBarAreRefusedWhileTheSideBarIsHidden() => WithWindow((window, announcer) => {
        window.Commands.Run(CommandId.WiderSideBar).Should().BeFalse();
        window.Commands.Run(CommandId.NarrowerSideBar).Should().BeFalse();

        announcer.Messages.Should().Equal("The side bar is hidden.", "The side bar is hidden.");
        window.Splitter.PaneSize.Should().BeNull("it was never shown");
        return Task.CompletedTask;
    }, openFolder: false);

    // The bottom pane comes after the editor: the navigator takes any number of panes, each
    // skipped while it's hidden. A bare frame stands in for the window, a button for each pane's control.
    [Theory]
    [InlineData(true, true, new[] { 2, 0, 1 }, new[] { 0, 2, 1 })]
    [InlineData(false, true, new[] { 2, 1, 2 }, new[] { 2, 1, 2 })]
    [InlineData(true, false, new[] { 0, 1, 0 }, new[] { 0, 1, 0 })]
    public Task F6AndShiftF6GoRoundThePanesShownInTheirOrder(
        bool isExplorerShown,
        bool isBottomShown,
        int[] forward,
        int[] backward
    ) => WithPanes((panes, navigator, announcer, _) => {
        panes[0].Window.Show(isExplorerShown);
        panes[2].Window.Show(isBottomShown);

        foreach (var expected in forward) {
            navigator.Next();
            navigator.Current.Should().BeSameAs(panes[expected]);
        }

        panes[1].Focus();
        foreach (var expected in backward) {
            navigator.Previous();
            navigator.Current.Should().BeSameAs(panes[expected]);
        }

        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task F6WithTheEditorAloneShownStaysAndSaysSo() => WithPanes((panes, navigator, announcer, _) => {
        panes[0].Window.Hide();
        panes[2].Window.Hide();

        navigator.Next();
        navigator.Previous();

        navigator.Current.Should().BeSameAs(panes[1]);
        announcer.Messages.Should().Equal("No other pane is shown.", "No other pane is shown.");
    });

    [Fact]
    public Task F6WithTheFocusInNoPaneGoesToTheEditor() => WithPanes((panes, navigator, announcer, outside) => {
        outside.SetFocus();
        navigator.Current.Should().BeNull();

        navigator.Next();

        navigator.Current.Should().BeSameAs(panes[1]);
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task EscapeInTheBottomPaneReturnsToTheEditorButNotFromATreesRenameField() => WithPanes((panes, navigator, _, _) => {
        panes[2].Focus();
        navigator.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeTrue();
        navigator.Current.Should().BeSameAs(panes[1]);

        // A field of a page, such as what to search for, has nothing for Escape to cancel.
        new TextCtrl(panes[2].Window).SetFocus();
        navigator.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeTrue();
        navigator.Current.Should().BeSameAs(panes[1]);

        TreeCtrl tree = new(panes[2].Window, style: TreeCtrlStyle.EditLabels);
        tree.SetFocus();
        tree.EditLabel(tree.AddRoot("a.txt"));
        var field = Window.FindFocus();
        field.Should().BeOfType<TextCtrl>();
        navigator.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeFalse("the field cancels its own edit");
        Window.FindFocus().Should().BeSameAs(field);
    });

    [Fact]
    public Task RefusesAnEditorThatIsntAmongThePanes() => Gui.Run(() => {
        Frame frame = new(null, nameof(PaneNavigatorTests));
        try {
            NavigatedPane one = new(new Panel(frame), () => { });
            NavigatedPane other = new(new Panel(frame), () => { });

            FluentActions.Invoking(() => new PaneNavigator([one], other, new CapturingAnnouncer()))
                .Should().Throw<ArgumentException>();
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>
    /// Shows a bare frame in the background with three panes, explorer, editor and bottom, each a panel
    /// holding a button that takes its focus, and a button outside them, the focus in the editor's;
    /// runs <paramref name="body"/> with the panes, a navigator over them, its announcer and the button
    /// outside; and destroys the frame.
    /// </summary>
    private static Task WithPanes(
        Action<IReadOnlyList<NavigatedPane>, PaneNavigator, CapturingAnnouncer, Button> body
    ) => Gui.Run(() => {
        Frame frame = new(null, nameof(PaneNavigatorTests));
        try {
            frame.Size = frame.FromDip(WindowSize);
            BoxSizer sizer = new(Orientation.Vertical);
            List<NavigatedPane> panes = [];
            foreach (var name in PaneNames) {
                Panel panel = new(frame);
                Button control = new(panel, name);
                panes.Add(new NavigatedPane(panel, control.SetFocus));
                sizer.Add(panel, new SizerFlags(1).Expand());
            }

            Button outside = new(frame, "Outside");
            sizer.Add(outside);
            frame.Sizer = sizer;
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            PaneNavigator navigator = new(panes, panes[1], announcer);
            panes[1].Focus();
            body(panes, navigator, announcer, outside);
        } finally {
            frame.Destroy();
        }
    });
}
