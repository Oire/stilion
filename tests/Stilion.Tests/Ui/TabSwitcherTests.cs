using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Ctrl+Tab and Ctrl+Shift+Tab, in tab order and most recently used first, with what each says
/// through the announcer, the Ctrl key held and released as the GUI thread's keyboard state says.
/// </summary>
public sealed class TabSwitcherTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);


    /// <summary>The documents after the first, a.</summary>
    private static readonly string[] LaterNames = ["b", "c", "d"];

    /// <summary>A folder of this test class's own, for the settings.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "TabSwitcherTests",
        Guid.NewGuid().ToString("N")
    );

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Shows a main window at a fixed size with Ctrl+Tab in <paramref name="order"/> and the
    /// documents a, b, c and d, used in that order, so d is current; runs <paramref name="body"/>
    /// with what it announces, and destroys the window.
    /// </summary>
    private Task WithWindow(CtrlTabOrder order, Func<MainWindow, CapturingAnnouncer, Task> body) => Gui.Run(async () => {
        var settings = SettingsWith(order);
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, settings: settings);
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            window.Page.UntitledName = "a";
            foreach (var name in LaterNames) {
                window.Tabs.AddUntitled().UntitledName = name;
            }

            announcer.Clear();
            await body(window, announcer);
        } finally {
            window.Destroy();
        }
    });

    private Task WithWindow(CtrlTabOrder order, Action<MainWindow, CapturingAnnouncer> body) =>
        WithWindow(order, (window, announcer) => {
            body(window, announcer);
            return Task.CompletedTask;
        });

    /// <summary>Settings of a folder of the test's own, with Ctrl+Tab in <paramref name="order"/>.</summary>
    private SettingsService SettingsWith(CtrlTabOrder order) {
        AppFolders folders = new(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        SettingsService settings = new(folders);
        settings.Update(settings.Current with { General = new GeneralSettings { CtrlTabOrder = order } });
        return settings;
    }

    /// <summary>The name of the current document.</summary>
    private static string CurrentName(MainWindow window) => window.Page.DocumentName;

    /// <summary>Runs Window, Next Tab with Ctrl held, as Ctrl+Tab does.</summary>
    private static void PressControlTab(MainWindow window) =>
        KeyPresser.WithControlDown(() => window.Commands.Run(CommandId.NextTab).Should().BeTrue());

    /// <summary>Runs Window, Previous Tab with Ctrl held, as Ctrl+Shift+Tab does.</summary>
    private static void PressControlShiftTab(MainWindow window) =>
        KeyPresser.WithControlDown(() => window.Commands.Run(CommandId.PreviousTab).Should().BeTrue());

    [Fact]
    public Task SwitchesAtOnceInTabOrderAndGoesRound() => WithWindow(CtrlTabOrder.TabOrder, (window, announcer) => {
        CurrentName(window).Should().Be("d");

        PressControlTab(window);
        CurrentName(window).Should().Be("a", "Ctrl+Tab goes from the last tab to the first");
        window.Switcher.IsChoosing.Should().BeFalse("in tab order, each press switches");
        PressControlTab(window);
        CurrentName(window).Should().Be("b");
        PressControlShiftTab(window);
        PressControlShiftTab(window);
        CurrentName(window).Should().Be("d", "Ctrl+Shift+Tab goes from the first tab to the last");

        // The editor that takes the focus is named after its document, which the screen reader
        // says as the focus moves.
        announcer.Messages.Should().BeEmpty();
        window.Title.Should().StartWith("d - ");
    });

    [Fact]
    public Task AnnouncesEachDocumentWhileCtrlIsHeldAndSwitchesWhenItIsReleased() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            window.Tabs.RecentlyUsed.Select(page => page.DocumentName).Should().Equal("d", "c", "b", "a");

            PressControlTab(window);
            PressControlTab(window);

            announcer.Announced.Should().Equal(("c", AnnouncementPriority.High), ("b", AnnouncementPriority.High));
            CurrentName(window).Should().Be("d", "nothing switches while Ctrl is held");
            window.Switcher.IsChoosing.Should().BeTrue();
            window.Switcher.Chosen!.DocumentName.Should().Be("b");

            KeyPresser.ReleaseControl(window.Editor.NativeHandle);

            CurrentName(window).Should().Be("b");
            window.Switcher.IsChoosing.Should().BeFalse();
            window.Tabs.RecentlyUsed.Select(page => page.DocumentName).Should().Equal("b", "d", "c", "a");
            announcer.Messages.Should().HaveCount(2, "the switch says nothing more: the focus says the name");
        });

    [Fact]
    public Task GoesBackFromTheLeastRecentlyUsedWithCtrlShiftTab() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            PressControlShiftTab(window);
            PressControlShiftTab(window);
            PressControlTab(window);
            PressControlTab(window);
            PressControlTab(window);

            announcer.Messages.Should().Equal("a", "b", "a", "d", "c");
            KeyPresser.ReleaseControl(window.Editor.NativeHandle);
            CurrentName(window).Should().Be("c");
        });

    [Fact]
    public Task EscapeWhileCtrlIsHeldStaysAndSaysWhere() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            PressControlTab(window);

            KeyPresser.PressEscapeWithControl(window.Editor.NativeHandle);

            window.Switcher.IsChoosing.Should().BeFalse();
            announcer.Announced.Should().Equal(("c", AnnouncementPriority.High), ("d", AnnouncementPriority.High));
            KeyPresser.ReleaseControl(window.Editor.NativeHandle);
            CurrentName(window).Should().Be("d", "releasing Ctrl after Escape switches to nothing");
            window.Tabs.RecentlyUsed[0].DocumentName.Should().Be("d");
        });

    // The switcher listens to the editor's keys beside its page, which takes these from RichEdit.
    [Theory]
    [InlineData(KeyPresser.Return, '\r', "  ab\n  c")]
    [InlineData(KeyPresser.Tab, '\t', "  ab    c")]
    public Task AKeyThePageHandlesIsTypedOnce(int key, char character, string expected) =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, _) => {
            window.Page.SetText("  abc");
            window.Editor.Select(4..4);

            KeyPresser.PressKey(window.Editor.NativeHandle, key, character);

            window.Editor.Value.Should().Be(expected);
        });

    [Fact]
    public Task EscapeWithoutChoosingReachesTheEditor() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            List<KeyCode> keys = [];
            window.Editor.KeyDown += (_, e) => {
                e.Skip();
                keys.Add(e.KeyCode);
            };

            KeyPresser.PressEscapeWithControl(window.Editor.NativeHandle);

            keys.Should().Equal(KeyCode.Escape);
            announcer.Messages.Should().BeEmpty();
        });

    [Theory]
    [InlineData("tree")]
    [InlineData("strip")]
    public Task CtrlReleasedOutsideAnEditorSwitchesToo(string where) =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            Window focused = where == "tree" ? window.Explorer.Tree : window.Tabs.Book;
            focused.SetFocus();

            PressControlTab(window);
            announcer.Announced.Should().Equal(("c", AnnouncementPriority.High));
            KeyPresser.ReleaseControl(focused.NativeHandle);

            window.Switcher.IsChoosing.Should().BeFalse();
            CurrentName(window).Should().Be("c", "the release is heard wherever the focus is");
        });

    [Fact]
    public Task EscapeInTheTreeWhileCtrlIsHeldStays() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            window.Explorer.Tree.SetFocus();
            PressControlTab(window);

            KeyPresser.PressEscapeWithControl(window.Explorer.Tree.NativeHandle);

            window.Switcher.IsChoosing.Should().BeFalse();
            announcer.Announced.Should().Equal(("c", AnnouncementPriority.High), ("d", AnnouncementPriority.High));
            KeyPresser.ReleaseControl(window.Explorer.Tree.NativeHandle);
            CurrentName(window).Should().Be("d");
        });

    [Fact]
    public Task AReleaseNothingHeardSwitchesOnceTheWindowIsIdle() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, async (window, _) => {
            PressControlTab(window);
            window.Switcher.IsChoosing.Should().BeTrue();

            // Ctrl is up in the thread's state now, as after a release that came to no watched control.
            await Gui.WaitUntil(() => !window.Switcher.IsChoosing);

            CurrentName(window).Should().Be("c", "the choice announced is the one switched to, at once");
        });

    // Window, Next Tab from the menu, with no Ctrl held: nothing would end the choice.
    [Fact]
    public Task SwitchesAtOnceWithoutCtrlHeld() => WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
        window.Commands.Run(CommandId.NextTab).Should().BeTrue();
        CurrentName(window).Should().Be("c");
        window.Commands.Run(CommandId.NextTab).Should().BeTrue();
        CurrentName(window).Should().Be("d", "the two used last take turns");

        window.Commands.Run(CommandId.PreviousTab).Should().BeTrue();
        CurrentName(window).Should().Be("a", "Previous Tab goes to the one used longest ago");

        window.Switcher.IsChoosing.Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task ForgetsTheChoiceWhenTheWindowGoesToTheBackground() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, (window, announcer) => {
            PressControlTab(window);

            window.Switcher.Forget();
            KeyPresser.ReleaseControl(window.Editor.NativeHandle);

            CurrentName(window).Should().Be("d");
            announcer.Messages.Should().Equal("c");
        });

    [Fact]
    public Task ForgetsTheChoiceWhenADocumentItWentThroughCloses() =>
        WithWindow(CtrlTabOrder.MostRecentlyUsed, async (window, announcer) => {
            PressControlTab(window);
            var c = window.Switcher.Chosen!;

            (await window.Tabs.CloseAsync(c)).Should().BeTrue();
            KeyPresser.ReleaseControl(window.Editor.NativeHandle);

            window.Switcher.IsChoosing.Should().BeFalse();
            CurrentName(window).Should().Be("d");
        });

    [Fact]
    public Task ReadsTheOrderFromTheSettingsAtEachPress() => Gui.Run(() => {
        var settings = SettingsWith(CtrlTabOrder.MostRecentlyUsed);
        var window = MainWindowBuilder.Build(settings: settings);
        try {
            window.Page.UntitledName = "a";
            window.Tabs.AddUntitled().UntitledName = "b";
            window.Tabs.AddUntitled().UntitledName = "c";
            window.Tabs.Select(window.Tabs.Pages[0]);

            window.Commands.Run(CommandId.NextTab);
            CurrentName(window).Should().Be("c", "c was used before a");

            settings.Update(settings.Current with { General = new GeneralSettings { CtrlTabOrder = CtrlTabOrder.TabOrder } });
            window.Commands.Run(CommandId.NextTab);
            CurrentName(window).Should().Be("a", "in tab order, a comes after c");
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task CannotSwitchWithASingleDocument() => Gui.Run(() => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            window.Switcher.CanSwitch.Should().BeFalse();
            window.Commands.Run(CommandId.NextTab).Should().BeFalse();
            KeyPresser.WithControlDown(() => window.Commands.Run(CommandId.PreviousTab).Should().BeFalse());
            window.Switcher.IsChoosing.Should().BeFalse();
            announcer.Messages.Should().BeEmpty();
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task KeepsTheFocusInTheEditorAfterEachSwitch() => WithWindow(CtrlTabOrder.MostRecentlyUsed, async (window, _) => {
        // The window's own focus, which the system gives a window in the background too.
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
        PressControlTab(window);
        Window.FindFocus().Should().BeSameAs(window.Editor, "choosing leaves the focus where it was");
        KeyPresser.ReleaseControl(window.Editor.NativeHandle);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor && CurrentName(window) == "c");

        window.Commands.Run(CommandId.PreviousTab);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor && CurrentName(window) == "a");
    });
}
