using AwesomeAssertions;
using Oire.Punctum.Utils;

namespace Oire.Punctum.Tests.Utils;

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

    // No catalog is embedded yet, so whatever the setting, and whatever Windows' language, the
    // interface stays in English, wxWidgets' stock labels too.
    [Theory]
    [InlineData("")]
    [InlineData("en")]
    [InlineData("xx")]
    public Task ApplyPutsTheInterfaceInALanguageThereIsACatalogFor(string setting) => Gui.Run(() => {
        InterfaceLanguages.Apply(setting).Should().Be("en");
        WxKit.Translations.Current.Should().NotBeNull();
    });

    [Fact]
    public Task NamesALanguageInItself() => Gui.Run(() => {
        InterfaceLanguages.NativeName("en").Should().Be("English");
        InterfaceLanguages.NativeName("fr").Should().Be("Français");
        InterfaceLanguages.NativeName("qq").Should().Be("qq", "wxWidgets doesn't know it");
    });
}
