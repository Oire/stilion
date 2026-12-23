using AwesomeAssertions;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// Puts the interface in a language for one test, and back in English, laid out left to right, when disposed.
/// Create and dispose it on the GUI thread, before and after every window of the test.
/// </summary>
internal sealed class InterfaceLanguageScope: IDisposable {
    private readonly LayoutDirection direction = Application.LayoutDirection;

    /// <summary>The interface in <paramref name="language"/>, from the catalog embedded in <c>stilion.dll</c>.</summary>
    public InterfaceLanguageScope(string language) => Check(language, InterfaceLanguages.Apply(language));

    /// <summary>The interface in <paramref name="language"/>, from <paramref name="catalog"/>, a test's own.</summary>
    public InterfaceLanguageScope(string language, PoCatalog catalog) =>
        Check(language, InterfaceLanguages.Apply(language, new SampleTranslationsLoader(language, catalog)));

    public void Dispose() {
        // The test program sets no translations up, so none is what it started with.
        Translations.Current = null;
        Application.LayoutDirection = direction;
        RightToLeftText.IsOn = direction == LayoutDirection.RightToLeft;
    }

    /// <summary>Fails a test that would otherwise pass in English without saying so.</summary>
    private static void Check(string language, string applied) {
        applied.Should().Be(language);
        if (language != InterfaceLanguages.English) {
            Translations.Current!.IsLoaded(App.Name).Should().BeTrue($"there is a catalog for {language}");
        }
    }
}
