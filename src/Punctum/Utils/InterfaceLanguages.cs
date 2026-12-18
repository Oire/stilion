using System.Globalization;
using Oire.Punctum.Services.Configuration;
using Serilog;
using WxKit;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Utils;

/// <summary>
/// The interface languages Punctum offers: English, which its strings are written in, then every
/// language whose catalog is embedded in <c>punctum.exe</c> (WxKit's build embeds
/// <c>locale/&lt;language&gt;/Punctum.mo</c> from the <c>po</c> folder), each named in itself, so a user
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
    public static IReadOnlyList<string> Codes => field ??= ReadCodes();

    /// <summary>
    /// The language a <see cref="GeneralSettings.InterfaceLanguage"/> value names among
    /// <see cref="Codes"/>, or null for Windows' display language: for
    /// <see cref="GeneralSettings.SystemLanguage"/>, or a language Punctum has no catalog for. A
    /// regional value such as <c>pt-BR</c> matches its own catalog first, then its language's.
    /// </summary>
    public static string? Resolve(string? setting) {
        if (String.IsNullOrWhiteSpace(setting)) {
            return null;
        }

        var wanted = setting.Trim().Replace('-', '_');
        return Codes.FirstOrDefault(code => code.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? Codes.FirstOrDefault(code => code.Equals(wanted.Split('_')[0], StringComparison.OrdinalIgnoreCase));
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
    /// into the one the user prefers among <see cref="Codes"/>, so Punctum's text and wxWidgets'
    /// stock labels are in the same language. Call it before making any window.
    /// </summary>
    /// <returns>The language the interface is in now, such as <c>en</c>.</returns>
    public static string Apply(string? setting) {
        Translations translations = new(Loader());
        try {
            var language = Resolve(setting) ?? translations.GetBestTranslation(App.Name) ?? English;
            translations.Language = language;
            translations.Domain = App.Name;
            translations.AddStandardCatalog();
            if (!translations.AddCatalog(App.Name)) {
                Log.Warning("Interface language: no catalog for {Language}", language);
            }

            Translations.Current = translations;
            Application.LayoutDirection = LanguageInfo.Find(language)?.LayoutDirection ?? LayoutDirection.LeftToRight;
            Log.Information("Interface language: setting={Setting} applied={Language}", setting, language);
            return language;
        } catch {
            translations.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The catalogs embedded in <c>punctum.exe</c>; named by its assembly rather than the entry one,
    /// which in tests is the test program.
    /// </summary>
    private static EmbeddedTranslationsLoader Loader() => new([typeof(InterfaceLanguages).Assembly]);

    private static List<string> ReadCodes() => [
        English,
        .. Loader().GetAvailableTranslations(App.Name)
            .Where(code => !code.Split('_', '-')[0].Equals(English, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase),
    ];
}
