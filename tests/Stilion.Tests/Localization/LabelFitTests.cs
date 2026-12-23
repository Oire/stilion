using AwesomeAssertions;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using WxKit;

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
                var widest = ((string[])[settings.General.Title, settings.Editor.Title, settings.Appearance.Title, settings.Files.Title])
                    .Max(title => list.GetTextExtent(title).Width);
                list.GetColumnWidth(0).Should().BeGreaterThan(widest).And.BeLessThanOrEqualTo(list.ClientSize.Width);
            }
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
