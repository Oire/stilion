using System.Globalization;
using Oire.Stilion.Services.Configuration;
using Serilog;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Utils;

/// <summary>
/// The interface languages Stilion offers: English, which its strings are written in, then every
/// language whose catalog is embedded in <c>stilion.exe</c> (WxKit's build embeds
/// <c>locale/&lt;language&gt;/Stilion.mo</c> from the project's <c>po</c> folder), each named in itself, so a user
/// who can't read the current language still finds theirs. <see cref="Apply"/> puts the setting in
/// force at startup.
/// </summary>
/// <remarks>
/// A window's text is translated when it's made, so a new language takes a new start: Settings says so.
/// Call every member on the GUI thread, or before the application runs.
/// </remarks>
internal static class InterfaceLanguages {
    /// <summary>The language the strings are written in, which has no catalog.</summary>
    public const string English = "en";

    /// <summary>English first, then every language with an embedded catalog, by code.</summary>
    public static IReadOnlyList<string> Codes => field ??= ReadCodes(Loader());

    /// <summary>
    /// The language a <see cref="GeneralSettings.InterfaceLanguage"/> value names among
    /// <see cref="Codes"/>, or null for Windows' display language: for
    /// <see cref="GeneralSettings.SystemLanguage"/>, or a language Stilion has no catalog for. A
    /// regional value such as <c>pt-BR</c> matches its own catalog first, then its language's.
    /// </summary>
    public static string? Resolve(string? setting) => Resolve(setting, Codes);

    private static string? Resolve(string? setting, IReadOnlyList<string> codes) {
        if (String.IsNullOrWhiteSpace(setting)) {
            return null;
        }

        var wanted = setting.Trim().Replace('-', '_');
        return codes.FirstOrDefault(code => code.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? codes.FirstOrDefault(code => code.Equals(wanted.Split('_')[0], StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A language's name in that language, with a capital first letter, such as <c>English</c> or
    /// <c>Français</c>; a language wxWidgets doesn't know keeps its code.
    /// </summary>
    public static string NativeName(string code) {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var name = LanguageInfo.Find(code)?.NativeName;
        if (String.IsNullOrEmpty(name)) {
            return code;
        }

        CultureInfo culture;
        try {
            culture = CultureInfo.GetCultureInfo(code.Replace('_', '-'));
        } catch (CultureNotFoundException) {
            culture = CultureInfo.InvariantCulture;
        }

        return String.Concat(name[..1].ToUpper(culture), name[1..]);
    }

    /// <summary>
    /// Translates the interface, wxWidgets' own text included, into the language
    /// <paramref name="setting"/> names (<see cref="Resolve"/>), or, for Windows' display language,
    /// into the one the user prefers among <see cref="Codes"/>, so Stilion's text and wxWidgets'
    /// stock labels are in the same language, and lays the windows made from now on out in its direction:
    /// right to left for Hebrew. What holds code, paths or patterns stays left to right
    /// (<see cref="Ui.TextDirection"/>). Call it before making any window.
    /// </summary>
    /// <returns>The language the interface is in now, such as <c>en</c>.</returns>
    public static string Apply(string? setting) => Apply(setting, Resolve(setting), Loader());

    /// <summary>
    /// <see cref="Apply(String)"/> from the catalogs <paramref name="loader"/> gives rather than those
    /// embedded in <c>stilion.exe</c>, for a test's own.
    /// </summary>
    internal static string Apply(string? setting, TranslationsLoader loader) =>
        Apply(setting, Resolve(setting, ReadCodes(loader)), loader);

    /// <summary>
    /// <see cref="Apply(String)"/> with <paramref name="readPreferred"/> giving the language Windows prefers, null for
    /// none Stilion has, for a test on a computer in any language.
    /// </summary>
    internal static string Apply(string? setting, Func<string?> readPreferred) {
        ArgumentNullException.ThrowIfNull(readPreferred);

        return Apply(setting, Resolve(setting), Loader(), _ => readPreferred());
    }

    private static string Apply(
        string? setting,
        string? resolved,
        TranslationsLoader loader,
        Func<Translations, string?>? readPreferred = null
    ) {
        Translations translations = new(loader);
        try {
            readPreferred ??= static translations => translations.GetBestTranslation(App.Name);
            var language = resolved ?? Resolve(readPreferred(translations), ReadCodes(loader)) ?? English;
            translations.Language = language;
            translations.Domain = App.Name;
            translations.AddStandardCatalog();
            if (!translations.AddCatalog(App.Name)) {
                Log.Warning("Interface language: no catalog for {Language}", language);
            }

            Translations.Current = translations;
            Application.LayoutDirection = LanguageInfo.Find(language)?.LayoutDirection ?? LayoutDirection.LeftToRight;
            RightToLeftText.IsOn = Application.LayoutDirection == LayoutDirection.RightToLeft;
            Log.Information("Interface language: setting={Setting} applied={Language}", setting, language);
            return language;
        } catch {
            translations.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The catalogs embedded in <c>stilion.exe</c>; named by its assembly rather than the entry one,
    /// which in tests is the test program.
    /// </summary>
    private static EmbeddedTranslationsLoader Loader() => new([typeof(InterfaceLanguages).Assembly]);

    private static List<string> ReadCodes(TranslationsLoader loader) => [
        English,
        .. loader.GetAvailableTranslations(App.Name)
            .Where(code => !code.Split('_', '-')[0].Equals(English, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase),
    ];
}
