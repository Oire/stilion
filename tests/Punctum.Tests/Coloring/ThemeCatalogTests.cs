using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Services.Configuration;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// The themes the editor can be shown in, and the one it is shown in for the settings and what
/// Windows shows: light, dark, high contrast with the system's colors, or a fixed theme.
/// </summary>
public sealed class ThemeCatalogTests: IDisposable {
    private static readonly GrammarCatalog Grammars = new();

    /// <summary>The scopes of tokens most themes color, C#'s.</summary>
    private static readonly string[][] SampleScopes = [
        ["source.cs", "keyword.other.class.cs"],
        ["source.cs", "storage.type.class.cs"],
        ["source.cs", "entity.name.type.class.cs"],
        ["source.cs", "comment.line.double-slash.cs"],
        ["source.cs", "string.quoted.double.cs"],
        ["source.cs", "constant.numeric.decimal.cs"],
        ["source.cs", "entity.name.function.cs"],
        ["source.cs", "variable.other.readwrite.cs"],
        ["source.cs", "keyword.control.flow.return.cs"],
    ];

    private static readonly SystemTheme Light = new(SystemThemeKind.Light, 0x000000, 0xFFFFFF);
    private static readonly SystemTheme Dark = new(SystemThemeKind.Dark, 0xFFFFFF, 0x000000);

    /// <summary>Windows' High Contrast Black: white text on black.</summary>
    private static readonly SystemTheme HighContrastBlack = new(SystemThemeKind.HighContrast, 0xFFFFFF, 0x000000);

    /// <summary>Windows' High Contrast White: black text on white.</summary>
    private static readonly SystemTheme HighContrastWhite = new(SystemThemeKind.HighContrast, 0x000000, 0xFFFFFF);

    /// <summary>A themes folder of the test's own.</summary>
    private readonly string folder = Path.Combine(Path.GetTempPath(), "ThemeCatalogTests", Guid.NewGuid().ToString("N"));

    public ThemeCatalogTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private ThemeCatalog NewCatalog() => new(Grammars, folder);

    /// <summary>The colors of the theme named <paramref name="name"/>.</summary>
    private static ThemeColors Colors(ThemeCatalog catalog, string name) => catalog.Load(catalog.Find(name)!);

    [Fact]
    public void ListsEveryBundledThemeByNameInAlphabeticalOrder() {
        var catalog = NewCatalog();

        catalog.Themes.Select(theme => theme.Name).Should().Contain(
            ["Light+", "Dark+", "Light High Contrast", "Dark High Contrast", "Monokai", "Solarized Light", "Kimbie Dark"]
        );
        catalog.Themes.Should().HaveCount(Enum.GetValues<ThemeName>().Length, "every bundled theme is listed once");
        catalog.Themes.Should().OnlyContain(theme => !theme.IsImported && theme.Bundled != null);
        catalog.Themes.Select(theme => theme.DisplayName).Should().BeInAscendingOrder(StringComparer.CurrentCultureIgnoreCase);
    }

    [Fact]
    public void RefreshListsAThemeAnotherCatalogImportedAndSaysWhetherTheListChanged() {
        var first = NewCatalog();
        var second = NewCatalog();
        var path = Path.Combine(folder, "..", Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": { "editor.background": "#011627" } }""");
        try {
            first.Import(path);
        } finally {
            File.Delete(path);
        }

        second.Find("Night Owl").Should().BeNull("it was imported through the other catalog");
        second.Refresh().Should().BeTrue();
        second.Find("Night Owl").Should().NotBeNull();
        second.Refresh().Should().BeFalse("nothing changed since");
        first.Refresh().Should().BeFalse("it listed its own import");
    }

    [Fact]
    public void LoadsEveryBundledTheme() {
        var catalog = NewCatalog();

        foreach (var theme in catalog.Themes) {
            var colors = catalog.Load(theme);

            colors.DefaultForeground.Should().NotBe(colors.DefaultBackground, $"{theme.Name} shows its text");
            catalog.Load(theme).Should().BeSameAs(colors, "a theme is loaded once");
        }
    }

    [Fact]
    public void FindsAThemeWhateverItsCase() {
        var catalog = NewCatalog();

        catalog.Find("dark+")!.Name.Should().Be("Dark+");
        catalog.Find("No such theme").Should().BeNull();
    }

    [Fact]
    public void FollowingWindowsPicksLightPlusWhenWindowsIsLight() {
        var catalog = NewCatalog();

        var colors = catalog.Choose(new AppearanceSettings(), Light);

        colors.Should().BeSameAs(Colors(catalog, "Light+"));
        colors.DefaultBackground.Should().Be(0xFFFFFF);
    }

    [Fact]
    public void FollowingWindowsPicksDarkPlusWhenWindowsIsDark() {
        var catalog = NewCatalog();

        var colors = catalog.Choose(new AppearanceSettings(), Dark);

        colors.Should().BeSameAs(Colors(catalog, "Dark+"));
        colors.DefaultBackground.Should().Be(0x1E1E1E);
    }

    [Fact]
    public void FollowingWindowsPicksTheLightAndDarkThemesTheSettingsName() {
        var catalog = NewCatalog();
        AppearanceSettings appearance = new() { LightTheme = "Solarized Light", DarkTheme = "Monokai" };

        catalog.Choose(appearance, Light).Should().BeSameAs(Colors(catalog, "Solarized Light"));
        catalog.Choose(appearance, Dark).Should().BeSameAs(Colors(catalog, "Monokai"));
    }

    [Fact]
    public void AFixedThemeIsShownWhateverWindowsShows() {
        var catalog = NewCatalog();
        AppearanceSettings appearance = new() { ThemeMode = ThemeMode.Fixed, FixedTheme = "Kimbie Dark" };
        var kimbie = Colors(catalog, "Kimbie Dark");

        catalog.Choose(appearance, Light).Should().BeSameAs(kimbie);
        catalog.Choose(appearance, Dark).Should().BeSameAs(kimbie);
        catalog.Choose(appearance, HighContrastBlack).Should().BeSameAs(kimbie);
    }

    [Fact]
    public void AThemeNoOneHasGivesTheDefaultInItsPlace() {
        var catalog = NewCatalog();

        catalog.Choose(new AppearanceSettings { LightTheme = "Gone" }, Light).Should().BeSameAs(Colors(catalog, "Light+"));
        catalog.Choose(new AppearanceSettings { DarkTheme = "Gone" }, Dark).Should().BeSameAs(Colors(catalog, "Dark+"));
        catalog.Choose(new AppearanceSettings { ThemeMode = ThemeMode.Fixed, FixedTheme = "Gone" }, Light)
            .Should().BeSameAs(Colors(catalog, "Dark+"));
    }

    [Fact]
    public void HighContrastTakesTheSystemColorsAndTheDarkHighContrastThemeOnADarkWindow() {
        var catalog = NewCatalog();
        var themeColors = Colors(catalog, "Dark High Contrast");

        var colors = catalog.Choose(new AppearanceSettings(), HighContrastBlack);

        colors.DefaultForeground.Should().Be(0xFFFFFF);
        colors.DefaultBackground.Should().Be(0x000000);
        foreach (var scopes in SampleScopes) {
            var expected = themeColors.GetColor(scopes);
            colors.GetColor(scopes).Should().Be(
                ThemeColors.ContrastRatio(expected, 0x000000) >= ThemeCatalog.MinimumContrast ? expected : 0xFFFFFF,
                $"{scopes[1]} takes Dark High Contrast's color"
            );
        }

        catalog.Choose(new AppearanceSettings(), HighContrastBlack).Should().BeSameAs(colors, "the same system colors give the same theme");
    }

    [Fact]
    public void HighContrastTakesTheLightHighContrastThemeOnALightWindow() {
        var catalog = NewCatalog();
        var themeColors = Colors(catalog, "Light High Contrast");

        var colors = catalog.Choose(new AppearanceSettings { LightTheme = "Monokai" }, HighContrastWhite);

        colors.DefaultForeground.Should().Be(0x000000);
        colors.DefaultBackground.Should().Be(0xFFFFFF);
        var keyword = SampleScopes[0];
        colors.GetColor(keyword).Should().Be(themeColors.GetColor(keyword), "the keyword takes Light High Contrast's color, not Monokai's");
    }

    // A window color halfway between black and white: Light High Contrast's dark token colors don't
    // all keep 4.5:1 against it.
    [Fact]
    public void HighContrastGivesTheWindowTextColorToATokenWithTooLittleContrast() {
        var catalog = NewCatalog();
        SystemTheme gray = new(SystemThemeKind.HighContrast, 0x000000, 0x808080);
        var themeColors = Colors(catalog, "Light High Contrast");

        var colors = catalog.Choose(new AppearanceSettings(), gray);

        var fellBack = 0;
        foreach (var scopes in SampleScopes) {
            var color = colors.GetColor(scopes);
            var themeColor = themeColors.GetColor(scopes);
            if (ThemeColors.ContrastRatio(themeColor, 0x808080) < ThemeCatalog.MinimumContrast) {
                color.Should().Be(0x000000, $"{scopes[1]}'s color has too little contrast on gray");
                fellBack++;
            } else {
                color.Should().Be(themeColor, $"{scopes[1]}'s color has contrast enough");
            }
        }

        fellBack.Should().BePositive("some of the theme's colors are too dark for gray");
    }

    [Theory]
    [InlineData(0x000000, 0xFFFFFF, 21.0)]
    [InlineData(0xFFFFFF, 0xFFFFFF, 1.0)]
    [InlineData(0x777777, 0xFFFFFF, 4.48)]
    [InlineData(0x767676, 0xFFFFFF, 4.54)]
    [InlineData(0x0000FF, 0xFFFFFF, 4.0)]
    public void MeasuresContrastAsWcagDoes(int first, int second, double ratio) {
        ThemeColors.ContrastRatio(first, second).Should().BeApproximately(ratio, 0.01);
        ThemeColors.ContrastRatio(second, first).Should().BeApproximately(ratio, 0.01, "the order doesn't matter");
    }

    [Fact]
    public void ListsAndChoosesImportedThemes() {
        File.WriteAllText(Path.Combine(folder, "night.json"), """
            {
              "name": "Night Owl",
              "colors": { "editor.background": "#011627", "editor.foreground": "#d6deeb" },
              "tokenColors": [ { "scope": "keyword", "settings": { "foreground": "#c792ea" } } ]
            }
            """);
        var catalog = NewCatalog();

        var night = catalog.Find("Night Owl");
        night.Should().NotBeNull();
        night!.IsImported.Should().BeTrue();
        var colors = catalog.Choose(new AppearanceSettings { ThemeMode = ThemeMode.Fixed, FixedTheme = "Night Owl" }, Light);
        colors.DefaultBackground.Should().Be(0x271601);
        colors.GetColor(["source.cs", "keyword.other.class.cs"]).Should().Be(0xEA92C7);
    }

    [Fact]
    public void LeavesOutAnImportedFileThatIsNotJsonAndOneNamedAsABundledTheme() {
        File.WriteAllText(Path.Combine(folder, "broken.json"), "{ not json");
        File.WriteAllText(Path.Combine(folder, "copy.json"), """{ "name": "Dark+", "colors": {} }""");

        var catalog = NewCatalog();

        catalog.Themes.Should().HaveCount(Enum.GetValues<ThemeName>().Length);
        catalog.Find("Dark+")!.IsImported.Should().BeFalse();
    }

    [Fact]
    public void AnImportedThemeThatCanNoLongerBeReadGivesTheDefault() {
        var path = Path.Combine(folder, "fading.json");
        File.WriteAllText(path, """{ "name": "Fading", "colors": { "editor.background": "#123456" } }""");
        var catalog = NewCatalog();
        File.WriteAllText(path, "gone bad");

        catalog.Choose(new AppearanceSettings { ThemeMode = ThemeMode.Fixed, FixedTheme = "Fading" }, Light)
            .Should().BeSameAs(Colors(catalog, "Dark+"));
    }

    [Fact]
    public void ImportsNothingWithoutAThemesFolder() {
        ThemeCatalog catalog = new(Grammars, importedFolder: null);

        catalog.CanImport.Should().BeFalse();
        ((Action)(() => catalog.Import(Path.Combine(folder, "any.json")))).Should().Throw<InvalidOperationException>();
    }
}
