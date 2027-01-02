using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// What a screen reader is given to say in each language, through prism as in the app: the same announcements as in
/// English, each translated, with nothing in them meant for the eye or for the code.
/// </summary>
public sealed class SpokenTextTests {
    [Fact]
    public Task EveryAnnouncementIsSpokenInTheLanguage() => Gui.Run(() => {
        var english = Collect(InterfaceLanguages.English);

        english.Should().HaveCountGreaterThan(10).And.OnlyHaveUniqueItems();
        foreach (var language in PoCatalog.Languages) {
            var spoken = Collect(language);

            spoken.Should().HaveSameCount(english, language);
            spoken.Zip(english).Where(static pair => pair.First == pair.Second).Should().BeEmpty(language);
            spoken.Should().NotContain(static text => text.Contains('&') || text.Contains('{') || text.Contains(RightToLeftText.Mark));
        }
    });

    /// <summary>What a screen reader is told, in <paramref name="language"/>, of a few things done in a new window.</summary>
    private static List<string> Collect(string language) {
        using InterfaceLanguageScope scope = new(language);
        using RecordingBackends backends = new();
        using PrismAnnouncer prism = new(
            created => PrismAnnouncer.CreateInitialized(created, backends.ScreenReader),
            backends.Registry,
            CollectingSink.CreateLogger().Logger
        );
        var folders = TestFolders.ForRun();
        MainWindow window = new(folders, new SettingsService(folders), prism, FakeAssociationRegistry.CreateService()) { BringForward = static () => { } };
        try {
            MainWindowBuilder.ShowInBackground(window);
            foreach (var id in (CommandId[])[CommandId.Undo, CommandId.Redo, CommandId.Explorer, CommandId.WordWrap, CommandId.Notifications, CommandId.CheckForUpdates]) {
                window.Commands.Run(id);
            }

            window.Commands.Run(CommandId.WordWrap);
            window.HandleKey((KeyCode)'K', KeyModifiers.Control);
            window.HandleKey((KeyCode)'X', KeyModifiers.None);

            window.ShowText("one\n\ttwo\n#three#\n", ".txt");
            window.FindReplace.ShowFind();
            var dialog = window.FindReplace.Dialog!;
            foreach (var query in (string[])["", "#three#", "#four#"]) {
                dialog.FindField.Value = query;
                window.FindReplace.FindNext();
            }

            dialog.RegularExpressionBox.IsChecked = true;
            dialog.FindField.Value = "(one";
            window.FindReplace.FindNext();
            return [.. backends.Spoken.Select(static speech => speech.Text)];
        } finally {
            window.Destroy();
        }
    }
}
