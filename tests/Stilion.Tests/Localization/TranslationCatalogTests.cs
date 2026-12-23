using AwesomeAssertions;
using Oire.Stilion.Utils;
using static WxKit.Gettext;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// Every catalog in <c>src/Stilion/po</c> is embedded, loads, and translates every string of the template, with
/// no fuzzy entry, which WxKit's build leaves out without a word, and no empty one. The build itself checks
/// placeholders, mnemonics and shortcuts lost or added (msgfmt, WXKIT1001 to WXKIT1005), and
/// <c>scripts/Check-Catalogs.ps1</c> that the template is the code's. With no catalog they
/// pass, so the samples (<see cref="SampleCatalogs"/>) prove what they find.
/// </summary>
public sealed class TranslationCatalogTests {
    [Fact]
    public void TheTemplateHasTheStrings() {
        var template = PoCatalog.Template;

        template.Entries.Should().Contain(entry => entry.Text == "&File")
            .And.Contain(entry => entry.Plural == "{0} tabs")
            .And.OnlyHaveUniqueItems(entry => entry.Key);
    }

    [Fact]
    public void EveryCatalogIsEmbeddedAndOffered() =>
        InterfaceLanguages.Codes.Should().BeEquivalentTo([InterfaceLanguages.English, .. PoCatalog.Languages]);

    [Fact]
    public void EveryCatalogTranslatesEveryString() {
        var template = PoCatalog.Template;

        var problems = PoCatalog.Languages.SelectMany(language =>
            CatalogChecker.FindProblems(template, PoCatalog.For(language)).Select(problem => $"{language}: {problem}"));
        // Joined, so a failure lists them all.
        String.Join('\n', problems).Should().BeEmpty();
    }

    [Fact]
    public Task EveryCatalogLoads() => Gui.Run(() => {
        foreach (var language in PoCatalog.Languages) {
            using InterfaceLanguageScope scope = new(language);

            _("&File").Should().Be(PoCatalog.For(language).Entries.Single(static entry => entry.Key == "&File").Translations[0], language);
        }
    });

    [Fact]
    public void AGoodCatalogHasNoProblem() => FindProblems(SampleCatalogs.Good).Should().BeEmpty();

    [Fact]
    public void AFuzzyEntryIsFound() => FindProblems(SampleCatalogs.Fuzzy).Should().Equal("fuzzy: &File");

    [Fact]
    public void AHeaderWithoutPluralFormsIsFound() =>
        FindProblems(SampleCatalogs.NoPluralForms).Should().Equal("no Plural-Forms", "plural forms: {0} tab");

    [Fact]
    public void AnEmptyEntryIsFound() => FindProblems(SampleCatalogs.Empty).Should().Equal("empty: &File");

    [Fact]
    public void AnEmptyPluralFormIsFound() => FindProblems(SampleCatalogs.EmptyForm).Should().Equal("empty: {0} tab");

    [Fact]
    public void AMissingStringIsFound() => FindProblems(SampleCatalogs.Missing).Should().Equal("missing: &File");

    // The samples the other checks load go through the same way as an embedded catalog.
    [Fact]
    public Task ASampleTranslatesTheInterface() => Gui.Run(() => {
        using (new InterfaceLanguageScope("he", SampleCatalogs.Good)) {
            _("&File").Should().Be("&קובץ");
            _n("{0} tab", "{0} tabs", 3, 3).Should().Be("3 לשוניות");
            _("&Edit").Should().Be("&Edit", "the sample doesn't translate it");
        }

        _("&File").Should().Be("&File");
    });

    private static IReadOnlyList<string> FindProblems(PoCatalog catalog) =>
        CatalogChecker.FindProblems(SampleCatalogs.Template, catalog);
}
