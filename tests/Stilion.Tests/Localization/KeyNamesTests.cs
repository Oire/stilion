using AwesomeAssertions;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// Keys have the names of the interface language's keyboards everywhere, such as Strg+N in German, and every
/// shortcut still works in every language: wxWidgets reads each from the text its menu item shows.
/// </summary>
public sealed class KeyNamesTests {
    /// <summary>Every key that has a name of its own, as the code writes it.</summary>
    private static readonly string[] Keys = [
        "Delete", "Insert", "Back", "Enter", "Esc", "Space", "Tab", "Home", "End", "PageUp", "PageDown", "Left", "Right", "Up", "Down",
    ];

    [Theory]
    [InlineData("en", "Ctrl+Shift+N", "Ctrl+Shift+N")]
    [InlineData("en", "Ctrl+K RIGHT", "Ctrl+K Right")]
    [InlineData("de", "Ctrl+Shift+N", "Strg+Umschalt+N")]
    [InlineData("de", "Delete", "Entf")]
    [InlineData("de", "Ctrl+K RIGHT", "Strg+K Pfeil rechts")]
    [InlineData("de", "Ctrl++", "Strg++")]
    [InlineData("de", "Ctrl+,", "Strg+,")]
    [InlineData("de", "+", "+")]
    [InlineData("fr", "Ctrl+Shift+N", "Ctrl+Maj+N")]
    [InlineData("fr", "Shift+F3", "Maj+F3")]
    [InlineData("fr", "PageUp", "Page préc.")]
    [InlineData("ru", "Ctrl+Shift+Delete", "Ctrl+Shift+Delete")]
    [InlineData("uk", "Ctrl+Shift+Delete", "Ctrl+Shift+Delete")]
    [InlineData("he", "Ctrl+Shift+Delete", "Ctrl+Shift+Delete")]
    public Task NamesEachKeyAsTheLanguagesKeyboardsDo(string language, string shortcut, string expected) => Gui.Run(() => {
        using InterfaceLanguageScope scope = new(language);

        KeyNames.Show(shortcut).Should().Be(expected);
    });

    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task WxWidgetsReadsEachNameAsItsKey(string language) => Gui.Run(() => {
        using var scope = ScopeOf(language);

        foreach (var key in Keys) {
            foreach (var modifiers in (string[])["Ctrl+", "Alt+", "Shift+", "Ctrl+Alt+Shift+"]) {
                var shown = KeyNames.Show(modifiers + key);

                Accelerator.Parse(shown, 1).Should().Be(Accelerator.Parse(modifiers + key, 1), shown);
            }
        }
    });

    // The window's own commands, their shortcuts pressed through the message loop as the keyboard's are, on a frame
    // where each only says that it ran.
    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task EveryShortcutRunsItsCommand(string language) => Gui.Run(async () => {
        using var scope = ScopeOf(language);
        List<CommandId> ran = [];
        CommandCatalog catalog = new();
        WindowCatalog.WithMainWindow(window => {
            foreach (var command in window.Commands.Commands.Where(static command => command.Menu != CommandMenu.Explorer)) {
                catalog.Add(command with { Run = () => ran.Add(command.Id), IsEnabled = null, IsChecked = null, Refused = null });
            }
        });
        Frame frame = new(null, nameof(KeyNamesTests), size: new Size(300, 200));
        try {
            // Not a text field, which takes Ctrl+X and the like for itself before the frame has them.
            ListBox field = new(frame);
            MenuBuilder.Attach(frame, catalog);
            ChordHandler chords = new(catalog, static _ => { }, new CapturingAnnouncer());
            frame.ShowWithoutActivating();
            field.SetFocus();
            var count = 0;
            foreach (var command in catalog.Commands.Where(static command => command.Shortcut is not null)) {
                foreach (var shortcut in command.ExtraShortcuts.Prepend(command.Shortcut!)) {
                    ran.Clear();
                    var keystrokes = shortcut.Split(' ').Select(static keystroke => Accelerator.Parse(keystroke, 1)).ToList();
                    if (keystrokes.Count > 1) {
                        keystrokes.ForEach(keystroke => chords.HandleKey(keystroke.Key, keystroke.Modifiers));
                    } else {
                        // The body's own time is up before the press waits its longest: a shortcut that does nothing is named.
                        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                        await Press(field.NativeHandle, keystrokes[0], () => ran.Count > 0 || DateTime.UtcNow > deadline);
                    }

                    ran.Should().Equal([command.Id], shortcut);
                    count++;
                }
            }

            count.Should().BeGreaterThan(30);
        } finally {
            frame.Destroy();
        }
    });

    [Theory]
    [InlineData("de", "Weitersuchen\tF3", "Rückwärts suchen\tUmschalt+F3", "Rückgängig\tStrg+Z")]
    [InlineData("fr", "Rechercher le suivant\tF3", "Rechercher le précédent\tMaj+F3", "Annuler\tCtrl+Z")]
    [InlineData("ru", "Найти далее\tF3", "Найти ранее\tShift+F3", "Отменить\tCtrl+Z")]
    [InlineData("uk", "Знайти далі\tF3", "Знайти попереднє\tShift+F3", "Скасувати\tCtrl+Z")]
    [InlineData("he", "חיפוש הבא\tF3", "חיפוש הקודם\tShift+F3", "ביטול\tCtrl+Z")]
    public Task AScreenReaderReadsTheKeysOfTheLanguage(string language, params string[] expected) => Gui.Run(async () => {
        using InterfaceLanguageScope scope = new(language);
        var window = MainWindowBuilder.Build();
        try {
            MainWindowBuilder.ShowInBackground(window);
            var reading = PopupMenuCloser.ReadAndPressWhenShown(KeyPresser.F10, TimeSpan.FromSeconds(3));
            MenuBarOpener.Open(window, 1);

            (await reading)!.Value.Items.Select(static item => item.Name).Should().Contain(expected);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task AChordIsShownAndSaidInTheLanguagesKeys() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("de");
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            window.Commands.Find(CommandId.WiderSideBar)!.MenuLabel
                .Should().Be("Seitenleiste ver&breitern\tStrg+K Pfeil rechts" + AppCommand.ChordEnd);
            window.Tabs.EmptyMessage.Should().Contain("Strg+N").And.Contain("Strg+O").And.NotContain("Ctrl");

            window.Chords.HandleKey((KeyCode)'K', KeyModifiers.Control);
            window.Chords.HandleKey(KeyCode.Delete, KeyModifiers.Shift);

            announcer.Messages.Should().Equal(
                "Strg+K wurde gedrückt. Warten auf die zweite Taste.",
                "Strg+K Umschalt+Entf ist kein Befehl."
            );
        } finally {
            window.Destroy();
        }
    });

    // "Ctrl+," would show as ",+Ctrl" there; its mark keeps wxWidgets from reading it, so the window takes it itself.
    [Fact]
    public Task AShortcutThatEndsWithPunctuationHasAMarkInHebrew() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");

        WindowCatalog.WithMainWindow(window => {
            var settings = window.Commands.Find(CommandId.Settings)!;
            settings.MenuLabel.Should().EndWith("\tCtrl+,\u200E");
            window.Commands.Commands.Where(static command => command.IsShortcutMarked).Should().Equal(settings);
            window.Accelerators.Should().Contain(Accelerator.Parse("Ctrl+,", (int)CommandId.Settings));
        });
    });

    // Every name goes through KeyNames: one left in a catalog would stay Ctrl beside a menu's Strg.
    [Fact]
    public void NoStringNamesAKeyByItself() => PoCatalog.Template.Entries
        .Where(static entry => entry.Context != "keyboard key")
        .Select(static entry => entry.Text)
        .Should().NotContain(static text => text.Contains("Ctrl", StringComparison.Ordinal)
            || text.Contains("Shift+", StringComparison.Ordinal)
            || text.Contains("Alt+", StringComparison.Ordinal));

    private static InterfaceLanguageScope ScopeOf(string language) => language == InterfaceLanguages.English
        ? new InterfaceLanguageScope(language)
        : new InterfaceLanguageScope(language, PoCatalog.For(language));

    private static Task Press(nint window, Accelerator shortcut, Func<bool> condition) {
        // WinUser.h: VK_OEM_COMMA, VK_F1, VK_TAB; a letter's virtual key is its capital's code, as WxKit's is.
        var key = shortcut.Key switch {
            (KeyCode)',' => 0xBC,
            KeyCode.Tab => 0x09,
            >= KeyCode.F1 and <= KeyCode.F24 => 0x70 + (shortcut.Key - KeyCode.F1),
            _ => (int)shortcut.Key,
        };
        return shortcut.Modifiers switch {
            KeyModifiers.None => KeyPresser.Post(window, key, condition),
            KeyModifiers.Control => KeyPresser.PostWithControl(window, key, condition),
            KeyModifiers.Shift => KeyPresser.PostWithShift(window, key, condition),
            KeyModifiers.Alt => KeyPresser.PostWithAlt(window, key, condition),
            KeyModifiers.Control | KeyModifiers.Shift => KeyPresser.PostWithControlAndShift(window, key, condition),
            _ => throw new NotSupportedException($"The test can't press {shortcut} yet."),
        };
    }
}
