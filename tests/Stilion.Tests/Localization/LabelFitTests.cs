using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// No label, button, check box or radio button of a dialog is cut off at the size the dialog opens with, in any
/// language: other languages take more room than English.
/// </summary>
public sealed class LabelFitTests {
    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task EveryLabelHasTheRoomItNeeds(string language) => Gui.Run(() => {
        using var scope = language == InterfaceLanguages.English
            ? new InterfaceLanguageScope(language)
            : new InterfaceLanguageScope(language, PoCatalog.For(language));
        List<string> problems = [];
        var count = 0;

        WindowCatalog.WithDialogs((name, dialog) => {
            var labels = WindowCatalog.Visible(dialog)
                .Where(static control => control is StaticText or Button or CheckBox or RadioButton && control.Label.Length > 0)
                .ToList();
            count += labels.Count;
            problems.AddRange(labels.Where(static label => IsCutOff(label)).Select(label => $"{name}: {label.Label}"));
        });

        count.Should().BeGreaterThan(50, "the dialogs have been laid out");
        String.Join('\n', problems).Should().BeEmpty();
    });

    // The longest text under the tree: why every type of a kind but one stays as it is, and that Windows will ask about that one.
    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task TheFileAssociationsPageHasRoomForWhatItSays(string language) => Gui.Run(() => {
        using var scope = language == InterfaceLanguages.English
            ? new InterfaceLanguageScope(language)
            : new InterfaceLanguageScope(language, PoCatalog.For(language));
        FakeAssociationRegistry registry = new();
        var kind = FileKindCatalog.GetKinds().MaxBy(static kind => kind.Extensions.Count)!;
        registry.Registered[kind.Extensions[0]] = ["Other"];
        foreach (var extension in kind.Extensions.Skip(1)) {
            registry.Choices[extension] = "Other";
        }

        var folders = TestFolders.ForRun();
        Frame parent = new(null, nameof(LabelFitTests));
        try {
            using SettingsDialog dialog = new(
                parent,
                new SettingsService(folders),
                new ThemeCatalog(new GrammarCatalog(), folders.Themes),
                new AssociationService(registry, InstallationScope.User),
                new CapturingAnnouncer()
            );
            var page = dialog.Associations;
            dialog.ShowPage(page);
            var before = page.Note.Label;
            page.Tree.Control.SelectItem(page.Tree.Kinds.Single(node => node.Kind.ProgId == kind.ProgId).Item);

            KeyPresser.PressKey(page.Tree.Control.NativeHandle, 0x20, ' ');

            page.Note.Label.Should().NotBe(before);
            var controls = WindowCatalog.Visible(page).Where(static control => control is StaticText or Button or TextCtrl).ToList();
            controls.Should().Contain(page.Note).And.Contain(page.WindowsButton);
            String.Join('\n', controls.Where(static control => IsCutOff(control)).Select(static control => control.Label)).Should().BeEmpty();
            page.Tree.Control.Size.Height.Should().BeGreaterThan(page.FromDip(100));
        } finally {
            parent.Destroy();
        }
    });

    // The panel has the room the window gives it, a third of it at first, and its labels wrap under each other.
    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task TheSearchPageShowsItsLabelsWholeWithRoomForResults(string language) => Gui.Run(() => {
        using var scope = language == InterfaceLanguages.English
            ? new InterfaceLanguageScope(language)
            : new InterfaceLanguageScope(language, PoCatalog.For(language));

        WindowCatalog.WithSearchPage(window => {
            MainWindowBuilder.ShowInBackground(window);
            var page = window.SearchPane;
            page.ShowProblem(String.Empty);
            var labels = page.Children
                // How the search goes wraps by itself, a pixel lower than its best height.
                .Where(control => control is StaticText or Button or CheckBox && control.IsShown && control != page.Status)
                .ToList();

            labels.Should().HaveCount(8, "three fields and the results, three check boxes and a button");
            page.Status!.Size.Width.Should().BeGreaterThan(page.Status.BestSize.Width, "it's on one line, its note included");
            String.Join('\n', labels.Where(static label => IsCutOff(label)).Select(static label => label.Label)).Should().BeEmpty();
            page.Tree!.Size.Height.Should().BeGreaterThan(window.FromDip(40), "a few results show too");
        });
    });

    [Theory]
    [InlineData(600)]
    [InlineData(480)]
    public Task TheSearchPagesStatusTakesMoreLinesInANarrowWindow(int width) => Gui.Run(() => WindowCatalog.WithSearchPage(window => {
        window.Splitter.HidePane();
        window.Size = window.FromDip(new Size(width, 650));
        MainWindowBuilder.ShowInBackground(window);

        window.SearchPane.ShowStatus("Stopped at 20,000 results in 4,321 files, which is a lot of files and of results for a window as narrow as this.");

        var status = window.SearchPane.Status!;
        var text = status.GetTextExtent(status.Label);
        text.Width.Should().BeGreaterThan(status.Size.Width);
        status.Size.Height.Should().BeGreaterThanOrEqualTo((2 * text.Height) - 1);
    }));

    // A list, which has no best width of its own to compare: its titles were cut off in most languages.
    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task TheListOfTheSettingsPagesShowsTheirTitlesWhole(string language) => Gui.Run(() => {
        using var scope = language == InterfaceLanguages.English
            ? new InterfaceLanguageScope(language)
            : new InterfaceLanguageScope(language, PoCatalog.For(language));

        WindowCatalog.WithDialogs((_, dialog) => {
            if (dialog is SettingsDialog settings) {
                var list = settings.PageList;
                var widest = ((string[])[
                    settings.General.Title,
                    settings.Editor.Title,
                    settings.Appearance.Title,
                    settings.Files.Title,
                    settings.Associations.Title,
                ])
                    .Max(title => list.GetTextExtent(title).Width);
                list.GetColumnWidth(0).Should().BeGreaterThan(widest).And.BeLessThanOrEqualTo(list.ClientSize.Width);
            }
        });
    });

    [Theory]
    [MemberData(nameof(MnemonicTests.Languages), MemberType = typeof(MnemonicTests))]
    public Task TheStatusBarShowsItsTextsWhole(string language) => Gui.Run(() => {
        using var scope = language == InterfaceLanguages.English
            ? new InterfaceLanguageScope(language)
            : new InterfaceLanguageScope(language, PoCatalog.For(language));

        WindowCatalog.WithMainWindow(window => {
            MainWindowBuilder.ShowInBackground(window);
            var statusBar = window.StatusBar!;
            (StatusBarField Field, string Text)[] texts = [
                (StatusBarField.Position, _("Line {0}, column {1}", 12345, 125)),
                (StatusBarField.Encoding, _("UTF-8 with BOM")),
                (StatusBarField.Encoding, "ISO-8859-15"),
                (StatusBarField.LineEnding, "CRLF"),
                (StatusBarField.Language, _("Plain Text, large file")),
                .. ((int[])[1, 2, 5, 12, 21]).Select(static count =>
                    (StatusBarField.Notifications, _n("{0} notification", "{0} notifications", count, count))),
            ];

            foreach (var (field, text) in texts) {
                var room = statusBar.GetFieldRect((int)field)!.Value.Width - (2 * statusBar.Borders.Width);
                room.Should().BeGreaterThanOrEqualTo(statusBar.GetTextExtent(text).Width, $"{field} shows {text}");
            }

            // About a quarter in Russian and Ukrainian, a little more or less with each computer's fonts.
            statusBar.GetFieldRect((int)StatusBarField.Message)!.Value.Width
                .Should().BeGreaterThan(window.ClientSize.Width / 5, "messages need room too");
        });
    });

    // The check itself, on a button made too narrow and a label beyond its dialog's edge.
    [Fact]
    public Task ALabelWithTooLittleRoomIsFound() => Gui.Run(() => {
        Frame parent = new(null, nameof(LabelFitTests));
        using Dialog dialog = new(parent, "a", size: new Size(200, 200));
        try {
            Button narrow = new(dialog, "A label wider than the button", size: new Size(30, 30));
            StaticText beyond = new(dialog, "A label", position: new Point(dialog.ClientSize.Width - 5, 0));
            StaticText fits = new(dialog, "A label", position: new Point(0, 50));

            IsCutOff(narrow).Should().BeTrue();
            IsCutOff(beyond).Should().BeTrue();
            IsCutOff(fits).Should().BeFalse();
        } finally {
            parent.Destroy();
        }
    });

    /// <summary>Whether <paramref name="control"/> is smaller than its text needs, or goes beyond a window it's in.</summary>
    private static bool IsCutOff(Window control) {
        var best = control.BestSize;
        if (control.Size.Width < best.Width || control.Size.Height < best.Height) {
            return true;
        }

        for (var window = control; window is not TopLevelWindow && window.Parent is { } parent; window = parent) {
            if (window.Position.X < 0
                || window.Position.Y < 0
                || window.Position.X + window.Size.Width > parent.ClientSize.Width
                || window.Position.Y + window.Size.Height > parent.ClientSize.Height) {
                return true;
            }
        }

        return false;
    }
}
