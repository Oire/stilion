using AwesomeAssertions;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using NativeMethods = Oire.Stilion.Tests.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// The text wxWidgets writes itself, its stock buttons, its message boxes' OK and the About box's title, comes from
/// Stilion's own catalog where wxWidgets has none, as for Hebrew (<see cref="StockLabels"/>).
/// </summary>
public sealed class StockLabelTests {
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public Task StockButtonsAreTranslatedFromStilionsCatalog() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he", SampleCatalogs.Stock);

        WindowCatalog.WithDialogs((name, dialog) => {
            if (dialog is SettingsDialog) {
                LabelsOf(dialog).Should().Contain(["אישור", "ביטול", "ה&חלה"], name);
            }
        });
    });

    [Fact]
    public Task AMessageBoxsButtonAndTheAboutBoxsTitleAreTranslatedFromStilionsCatalog() => Gui.Run(async () => {
        using InterfaceLanguageScope scope = new("he", SampleCatalogs.Stock);
        Frame frame = new(null, nameof(StockLabelTests));
        try {
            frame.ShowWithoutActivating();
            var hasButton = false;
            var closed = DialogCloser.PressWhenShown(
                KeyPresser.Escape,
                Timeout,
                $"אודות {App.Name}",
                DialogCloser.DialogClass,
                box => hasButton = HasButton(box, "אישור")
            );

            AboutBox.Show(MainWindow.CreateAboutInfo(), frame);

            (await closed).Should().BeTrue("the box has the translated title");
            hasButton.Should().BeTrue("its button is translated");
        } finally {
            frame.Destroy();
        }
    });

    // A stock button of another kind has to join StockLabels, or it would stay in English in Hebrew.
    [Fact]
    public Task EveryButtonsLabelIsInTheTemplate() => Gui.Run(() => {
        HashSet<string> texts = [.. PoCatalog.Template.Entries.Select(static entry => entry.Text)];
        List<string> missing = [];

        void Check(string name, Window window) =>
            missing.AddRange(LabelsOf(window).Where(label => !texts.Contains(label)).Select(label => $"{name}: {label}"));

        WindowCatalog.WithMainWindow(window => Check("Main window", window));
        WindowCatalog.WithDialogs(Check);

        missing.Should().BeEmpty();
        texts.Should().Contain(StockLabels.All.Keys);
    });

    private static IEnumerable<string> LabelsOf(Window window) =>
        WindowCatalog.Visible(window).OfType<Button>().Select(static button => button.Label);

    /// <summary>Whether <paramref name="parent"/> holds a button labeled <paramref name="label"/>, however deep.</summary>
    private static bool HasButton(nint parent, string label) {
        if (NativeMethods.FindWindowEx(parent, 0, "Button", label) != 0) {
            return true;
        }

        for (var child = NativeMethods.FindWindowEx(parent, 0, null, null);
            child != 0;
            child = NativeMethods.FindWindowEx(parent, child, null, null)) {
            if (HasButton(child, label)) {
                return true;
            }
        }

        return false;
    }
}
