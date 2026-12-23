using System.Xml.Linq;
using NetSparkleUpdater;
using NetSparkleUpdater.AppCastHandlers;
using Serilog;

namespace Oire.Stilion.Services;

/// <summary>
/// Reads the appcast as NetSparkle does, with each update's release notes in the interface language. The build
/// adds them to each item as <c>&lt;oire:notes xml:lang="de"&gt;</c>, beside the standard
/// <c>&lt;description&gt;</c>, which is in English. Notes in the interface language take the description's place
/// before NetSparkle reads the appcast; without them, or when they can't be read, the English ones stay.
/// </summary>
/// <remarks>From SIC! (https://github.com/Oire/sic). Give it only an appcast whose signature was checked.</remarks>
internal sealed class LocalizedAppCastGenerator {
    /// <summary>The namespace of the notes' elements, the same as in <c>installer/AppcastNotes.psm1</c>.</summary>
    public const string NotesNamespace = "https://stilion.oire.dev/xml-namespaces/appcast";

    private static readonly XName NotesElement = XName.Get("notes", NotesNamespace);
    private static readonly XName LanguageAttribute = XNamespace.Xml + "lang";

    private readonly Func<string> getLanguage;
    private readonly ILogger logger;

    /// <param name="getLanguage">Gives the interface language, such as <c>de</c> or <c>pt_BR</c>.</param>
    /// <param name="logger">Where a problem with the notes is logged; Serilog's shared logger when null.</param>
    public LocalizedAppCastGenerator(Func<string> getLanguage, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(getLanguage);

        this.getLanguage = getLanguage;
        this.logger = (logger ?? Log.Logger).ForContext<LocalizedAppCastGenerator>();
    }

    /// <summary>The appcast in <paramref name="appcast"/>, its items' descriptions in the interface language.</summary>
    /// <exception cref="System.Xml.XmlException">It isn't XML.</exception>
    public AppCast DeserializeAppCast(string appcast) {
        ArgumentNullException.ThrowIfNull(appcast);

        return new XMLAppCastGenerator().DeserializeAppCast(Localize(appcast));
    }

    private string Localize(string appcast) {
        try {
            var language = getLanguage().Replace('_', '-');
            var document = XDocument.Parse(appcast, LoadOptions.PreserveWhitespace);
            foreach (var item in document.Descendants("item")) {
                if (FindNotes(item, language) is { } notes) {
                    item.SetElementValue("description", notes);
                }
            }

            return document.ToString(SaveOptions.DisableFormatting);
        } catch (Exception error) when (error is not OutOfMemoryException) {
            // The notes never stop a check: NetSparkle gets the appcast as it came.
            logger.Warning(error, "Couldn't read the translated release notes; the English ones stay");
            return appcast;
        }
    }

    /// <summary>
    /// The item's notes in exactly <paramref name="language"/>, or else in its primary language (<c>de</c> for
    /// <c>de-AT</c>); null leaves the English description.
    /// </summary>
    private static string? FindNotes(XElement item, string language) =>
        FindExactNotes(item, language) ?? FindExactNotes(item, language.Split('-')[0]);

    private static string? FindExactNotes(XElement item, string language) => item
        .Elements(NotesElement)
        .Where(notes => String.Equals(notes.Attribute(LanguageAttribute)?.Value, language, StringComparison.OrdinalIgnoreCase))
        .Select(notes => notes.Value)
        .FirstOrDefault(text => !String.IsNullOrWhiteSpace(text));
}
