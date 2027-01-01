using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// In every language Stilion is in, no two items of a menu, and no two controls of a window or a settings page,
/// have the same mnemonic, wxWidgets' own buttons included, and each that needs one has it: with a letter taken
/// twice, Alt and the letter move between the two instead of acting.
/// </summary>
public sealed partial class MnemonicTests {
    /// <summary>English, then every language with a catalog.</summary>
    /// <remarks>Each has a trait, so <c>Test-App.ps1 -Language</c> checks one catalog alone.</remarks>
    public static IEnumerable<TheoryDataRow<string>> Languages() =>
        PoCatalog.Languages.Prepend(InterfaceLanguages.English)
            .Select(static language => new TheoryDataRow<string>(language).WithTrait("Language", language));

    [Theory]
    [MemberData(nameof(Languages))]
    public Task EveryMenuAndWindowGivesEachLabelALetterOfItsOwn(string language) => Gui.Run(() => {
        // From the file rather than stilion.exe, so a translator checks a catalog without building.
        using var scope = language == InterfaceLanguages.English
            ? new InterfaceLanguageScope(language)
            : new InterfaceLanguageScope(language, PoCatalog.For(language));

        // Joined, so a failure lists them all.
        String.Join('\n', WindowCatalog.ReadLevels().SelectMany(static level => level.FindProblems())).Should().BeEmpty();
    });

    // The check above sees a catalog's letters: this one takes File's for Edit, New's for Save, and leaves Find's
    // button without any.
    [Fact]
    public Task ALetterTakenTwiceOrMissingInACatalogIsFound() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("uk", SampleCatalogs.Clashing);

        WindowCatalog.ReadLevels().SelectMany(static level => level.FindProblems()).Should().BeEquivalentTo(
            "Main window: Ф is taken by &Файл and Зм&фнити",
            "Search page: Ф is taken by &Файл and Зм&фнити",
            "Search page, searching: Ф is taken by &Файл and Зм&фнити",
            "Ripgrep missing: Ф is taken by &Файл and Зм&фнити",
            "Ripgrep not downloaded: Ф is taken by &Файл and Зм&фнити",
            "File not reloaded: Ф is taken by &Файл and Зм&фнити",
            "&Файл: N is taken by &New\tCtrl+N and Збереге&nня\tCtrl+S",
            "Find: Шукати далі has no mnemonic",
            "Replace: Шукати далі has no mnemonic",
            "Question Save: N is taken by Збереге&nня and Do&n't Save",
            "Question SaveChanges: N is taken by Збереге&nня and Do&n't Save"
        );
    });

    // The panel is hidden until the user shows it, and its buttons share Alt with the menu bar once it is.
    [Fact]
    public Task TheNotificationsPagesButtonsAreCheckedWithTheMenuBar() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new(InterfaceLanguages.English);

        WindowCatalog.ReadLevels().Single(static level => level.Name == "Main window")
            .Labels.Should().Contain(["&File", "&Dismiss", "&Clear All"]);
    });

    // A label with a mnemonic no level holds would never be checked in any language.
    [Fact]
    public Task EveryLabelWithAMnemonicIsChecked() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new(InterfaceLanguages.English);
        var labels = WindowCatalog.ReadLevels().SelectMany(static level => level.Labels)
            .Select(static label => label.Split('\t')[0]).Distinct().ToList();

        PoCatalog.Template.Entries.Select(static entry => entry.Text)
            .Where(CommandCatalog.HasMnemonic)
            .Where(text => !labels.Exists(label => Regex.IsMatch(label, Pattern(text))))
            .Should().BeEmpty("each is on a menu, in a window or in a question of WindowCatalog");
    });

    [Fact]
    public Task EveryDialogIsChecked() => Gui.Run(() => {
        HashSet<Type> made = [];
        WindowCatalog.WithDialogs((_, dialog) => made.Add(dialog.GetType()));

        var types = typeof(MainWindow).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(Dialog))).ToList();
        // One that others are made from, such as FilterListDialog, has no labels of its own.
        types.Where(type => !types.Exists(other => other.BaseType == type)).Should().BeSubsetOf(made);
    });

    /// <summary>A pattern for a label made from <paramref name="text"/>, anything in place of each placeholder.</summary>
    private static string Pattern(string text) =>
        "^" + PlaceholderPattern().Replace(Regex.Escape(text), ".*") + "$";

    /// <summary>A placeholder such as <c>{0}</c>, as <see cref="Regex.Escape"/> writes it.</summary>
    [GeneratedRegex(@"\\\{\d}")]
    private static partial Regex PlaceholderPattern();
}
