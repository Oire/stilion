using AwesomeAssertions;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Utils;

/// <summary>
/// The interface languages Settings offers: English first, then those with an embedded catalog; the
/// language a setting names; and each language's name in itself.
/// </summary>
public sealed class InterfaceLanguagesTests {
    [Fact]
    public void ListsEnglishFirst() {
        InterfaceLanguages.Codes[0].Should().Be("en");
        InterfaceLanguages.Codes.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("xx")]
    public void ResolvesWindowsLanguageAndALanguageWithNoCatalogToNull(string? setting) =>
        InterfaceLanguages.Resolve(setting).Should().BeNull();

    [Theory]
    [InlineData("en")]
    [InlineData("EN")]
    [InlineData("en-GB")]
    [InlineData("en_US")]
    public void ResolvesEnglishInAnyFormToItsCode(string setting) =>
        InterfaceLanguages.Resolve(setting).Should().Be("en");

    [Fact]
    public Task ApplyPutsTheInterfaceInEnglish() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("en");

        InterfaceLanguages.Apply("en").Should().Be("en");
        WxKit.Translations.Current.Should().NotBeNull();
    });

    // Whatever Windows' language, so the language depends on the machine once there are catalogs.
    [Theory]
    [InlineData("")]
    [InlineData("xx")]
    public Task ApplyFollowsWindowsToALanguageThereIsACatalogFor(string setting) => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("en");

        InterfaceLanguages.Codes.Should().Contain(InterfaceLanguages.Apply(setting));
    });

    [Fact]
    public Task NamesALanguageInItself() => Gui.Run(() => {
        InterfaceLanguages.NativeName("en").Should().Be("English");
        InterfaceLanguages.NativeName("fr").Should().Be("Français");
        InterfaceLanguages.NativeName("de").Should().Be("Deutsch");
        InterfaceLanguages.NativeName("ru").Should().Be("Русский");
        InterfaceLanguages.NativeName("uk").Should().Be("Українська");
        InterfaceLanguages.NativeName("he").Should().Be("עברית");
        InterfaceLanguages.NativeName("qq").Should().Be("qq", "wxWidgets doesn't know it");
    });
}
