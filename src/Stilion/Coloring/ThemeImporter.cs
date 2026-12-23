using System.Text.Encodings.Web;
using System.Text.Json;
using Oire.Stilion.Utils;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Coloring;

/// <summary>
/// Imports VS Code color themes into a folder of their own (<see cref="Utils.AppFolders.Themes"/>):
/// a theme's <c>.json</c> file, or every theme a VS Code extension's <c>.vsix</c> package contributes
/// (<c>contributes.themes</c> in its <c>package.json</c>).
/// </summary>
/// <remarks>
/// <para>
/// VS Code's theme files allow comments and trailing commas, and a theme may <c>include</c> another,
/// which may include another in turn. Each imported theme is written as one strict JSON file with
/// everything it includes folded in, the included theme's colors and rules first and the including
/// theme's after them, so its own win, as in VS Code: TextMateSharp follows only one <c>include</c>,
/// and its reader takes strict JSON alone. Only what Stilion reads is kept: the theme's name, its
/// <c>colors</c> that are strings, and its token rules with their scopes and their foreground,
/// background and font style.
/// </para>
/// <para>
/// What can't be imported throws an <see cref="InvalidDataException"/> whose message is one sentence
/// for the user, such as "Notes.json isn't a VS Code color theme.", and nothing of it is written.
/// </para>
/// </remarks>
internal sealed class ThemeImporter {
    /// <summary>How deep <c>include</c> goes before the theme is taken for including itself.</summary>
    private const int MaxIncludeDepth = 32;

    private const string NameKey = "name";
    private const string IncludeKey = "include";
    private const string ColorsKey = "colors";
    private const string TokenColorsKey = "tokenColors";
    private const string SettingsKey = "settings";
    private const string ScopeKey = "scope";
    private const string ForegroundKey = "foreground";
    private const string BackgroundKey = "background";
    private const string FontStyleKey = "fontStyle";

    /// <summary>The extension of a theme file, and of each imported theme's file.</summary>
    internal const string ThemeExtension = ".json";

    /// <summary>The extension of a VS Code extension's package.</summary>
    internal const string PackageExtension = ".vsix";

    /// <summary>Writes the JSON as TextMateSharp's reader takes it: letters outside ASCII as they are.</summary>
    private static readonly JsonWriterOptions WriterOptions = new() {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
    };

    private readonly GrammarCatalog grammars;
    private readonly string folder;
    private readonly Func<string, bool> isNameTaken;

    /// <summary>Imports into <paramref name="folder"/>.</summary>
    /// <param name="grammars">Reads each theme once it's folded together, to prove TextMateSharp takes it.</param>
    /// <param name="folder">The folder imported themes are written to; it exists.</param>
    /// <param name="isNameTaken">
    /// Whether a theme of the name given is bundled, so one imported under it would be hidden.
    /// </param>
    public ThemeImporter(GrammarCatalog grammars, string folder, Func<string, bool> isNameTaken) {
        ArgumentNullException.ThrowIfNull(grammars);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(isNameTaken);

        this.grammars = grammars;
        this.folder = folder;
        this.isNameTaken = isNameTaken;
    }

    /// <summary>
    /// Imports the theme file or extension package at <paramref name="path"/>: a <c>.vsix</c> file is
    /// read as a package, anything else as a theme file. A theme of the same name imported before is
    /// replaced.
    /// </summary>
    /// <returns>The names of the themes imported, as the theme list shows them.</returns>
    /// <exception cref="InvalidDataException">
    /// The file is no theme, or a package has none, or a theme includes a file that isn't there, or
    /// includes itself, or is named as a bundled theme is: the message says which, for the user.
    /// </exception>
    /// <exception cref="IOException">A file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written.</exception>
    public IReadOnlyList<string> Import(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return String.Equals(Path.GetExtension(path), PackageExtension, StringComparison.OrdinalIgnoreCase)
            ? ImportPackage(path)
            : [ImportFile(path)];
    }

    /// <summary>
    /// The name an imported theme's file has in the themes folder: its theme's name, with each
    /// character a file name can't hold as <c>_</c>, and <c>_</c> before a name Windows keeps for a
    /// device (<see cref="DeviceNames"/>).
    /// </summary>
    internal static string FileNameOf(string themeName) {
        ArgumentException.ThrowIfNullOrEmpty(themeName);

        var invalid = Path.GetInvalidFileNameChars();
        var name = new string([
            .. themeName.Select(character => Array.IndexOf(invalid, character) >= 0 ? '_' : character),
        ]);
        var stem = name.Trim().TrimEnd('.');
        return DeviceNames.Avoid((stem.Length == 0 ? "theme" : stem) + ThemeExtension);
    }

    /// <summary>Imports the theme file at <paramref name="path"/>, following its includes on disk.</summary>
    private string ImportFile(string path) {
        var fullPath = Path.GetFullPath(path);
        var shownName = Path.GetFileName(fullPath);
        var theme = Fold(
            fullPath,
            shownName,
            location => File.Exists(location) ? File.ReadAllText(location) : null,
            (from, relative) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(from) ?? String.Empty, relative)),
            StringComparer.OrdinalIgnoreCase
        );
        var name = theme.Name ?? Path.GetFileNameWithoutExtension(fullPath);
        Write(name, theme, shownName);
        return name;
    }

    /// <summary>
    /// Imports every theme the package at <paramref name="path"/> contributes, each named by its
    /// label, following includes inside the package. Nothing is written unless every theme reads, and
    /// two themes whose names make the same file name are written to files of their own, the later
    /// one's name ending in <c>-2</c>, <c>-3</c> and on.
    /// </summary>
    /// <exception cref="InvalidDataException">Two of the themes have the same name.</exception>
    private List<string> ImportPackage(string path) {
        var shownName = Path.GetFileName(path);
        VsixPackage package;
        try {
            package = VsixPackage.Open(path);
        } catch (InvalidDataException error) {
            // TRANSLATORS: {0} is a file's name, such as "python.vsix".
            throw new InvalidDataException(_("{0} isn't a VS Code extension.", shownName), error);
        }

        using (package) {
            List<(string Name, FoldedTheme Theme, string ShownName)> themes = [];
            foreach (var (label, themePath) in ContributedThemes(package.Manifest)) {
                var location = VsixPackage.Normalize(themePath)
                    // TRANSLATORS: {0} is a file's name.
                    ?? throw new InvalidDataException(_("{0} isn't a VS Code color theme.", themePath));
                var themeShownName = Path.GetFileName(location);
                var theme = Fold(
                    location,
                    themeShownName,
                    package.ReadText,
                    (from, relative) => VsixPackage.Normalize(VsixPackage.Resolve(from, relative)) ?? relative,
                    StringComparer.OrdinalIgnoreCase
                );
                var name = label ?? theme.Name ?? Path.GetFileNameWithoutExtension(location);
                themes.Add((name, theme, themeShownName));
            }

            if (themes.Count == 0) {
                // TRANSLATORS: {0} is the file name of a VS Code extension.
                throw new InvalidDataException(_("{0} has no color themes.", shownName));
            }

            if (themes.GroupBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(named => named.Count() > 1) is { } twice) {
                // TRANSLATORS: {0} is the file name of a VS Code extension, {1} a theme's name.
                throw new InvalidDataException(_("{0} has two themes named {1}.", shownName, twice.Key));
            }

            // Each proved before any is written.
            var written = themes
                .Select(theme => (theme.Name, Json: ToJson(theme.Name, theme.Theme, theme.ShownName)))
                .ToList();
            HashSet<string> fileNames = new(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, json) in written) {
                var fileName = FileNameOf(name);
                for (var number = 2; !fileNames.Add(fileName); number++) {
                    fileName = FileNameOf(name)[..^ThemeExtension.Length] + $"-{number}{ThemeExtension}";
                }

                WriteFile(fileName, json);
            }

            return [.. written.Select(theme => theme.Name)];
        }
    }

    /// <summary>
    /// The themes a manifest contributes, each with its label (null when it has none) and its path
    /// in the package.
    /// </summary>
    private static IEnumerable<(string? Label, string Path)> ContributedThemes(JsonElement manifest) {
        if (!manifest.TryGetProperty("contributes", out var contributes)
            || contributes.ValueKind != JsonValueKind.Object
            || !contributes.TryGetProperty("themes", out var themes)
            || themes.ValueKind != JsonValueKind.Array) {
            yield break;
        }

        foreach (var theme in themes.EnumerateArray()) {
            if (theme.ValueKind != JsonValueKind.Object || StringOf(theme, "path") is not { Length: > 0 } path) {
                continue;
            }

            var label = StringOf(theme, "label");
            yield return (String.IsNullOrWhiteSpace(label) ? null : label.Trim(), path);
        }
    }

    /// <summary>
    /// Reads the theme at <paramref name="location"/> with every theme it includes folded in.
    /// </summary>
    /// <param name="location">Where the theme is, as <paramref name="read"/> takes it.</param>
    /// <param name="shownName">The theme file's name, as messages name it.</param>
    /// <param name="read">Reads the text at a location, or gives null when there's no file there.</param>
    /// <param name="resolve">The location a path written in the file at a location names.</param>
    /// <param name="comparer">Tells two locations of the same file apart from others.</param>
    private static FoldedTheme Fold(
        string location,
        string shownName,
        Func<string, string?> read,
        Func<string, string, string> resolve,
        StringComparer comparer
    ) {
        var root = ReadJson(location, read) ?? throw NotATheme(shownName);
        if (!IsTheme(root)) {
            throw NotATheme(shownName);
        }

        var name = StringOf(root, NameKey);
        FoldedTheme theme = new() { Name = String.IsNullOrWhiteSpace(name) ? null : name.Trim() };
        HashSet<string> including = new(comparer) { location };
        Collect(root, location, shownName, read, resolve, including, theme);
        if (theme.Colors.Count == 0 && theme.Rules.Count == 0) {
            throw NotATheme(shownName);
        }

        return theme;
    }

    /// <summary>
    /// Adds what <paramref name="root"/>, the theme at <paramref name="location"/>, holds to
    /// <paramref name="theme"/>: first what it includes, then its own colors and rules.
    /// </summary>
    /// <param name="including">The themes being read, the one at <paramref name="location"/> among them.</param>
    private static void Collect(
        JsonElement root,
        string location,
        string shownName,
        Func<string, string?> read,
        Func<string, string, string> resolve,
        HashSet<string> including,
        FoldedTheme theme
    ) {
        if (StringOf(root, IncludeKey) is { Length: > 0 } include) {
            var included = resolve(location, include);
            if (including.Count >= MaxIncludeDepth || !including.Add(included)) {
                // TRANSLATORS: {0} is a theme's file name: a theme can include another theme's file.
                throw new InvalidDataException(_("{0} includes itself.", shownName));
            }

            var includedRoot = ReadJson(included, read)
                // TRANSLATORS: {0} is a theme's file name, {1} the file it includes.
                ?? throw new InvalidDataException(_("{0} includes {1}, which isn't there.", shownName, include));
            if (!IsTheme(includedRoot)) {
                throw NotATheme(Path.GetFileName(included));
            }

            Collect(includedRoot, included, shownName, read, resolve, including, theme);
            including.Remove(included);
        }

        if (root.TryGetProperty(ColorsKey, out var colors) && colors.ValueKind == JsonValueKind.Object) {
            foreach (var color in colors.EnumerateObject()) {
                if (color.Value.ValueKind == JsonValueKind.String) {
                    theme.Colors[color.Name] = color.Value.GetString()!;
                }
            }
        }

        // The tmTheme form's rules, then VS Code's.
        AddRules(root, SettingsKey, theme);
        if (root.TryGetProperty(TokenColorsKey, out var tokenColors)
            && tokenColors.ValueKind == JsonValueKind.String) {
            // A path to a file of rules. A .tmTheme file is a property list, not JSON, and is skipped.
            var rulesLocation = resolve(location, tokenColors.GetString()!);
            switch (ReadJson(rulesLocation, read)) {
                case { ValueKind: JsonValueKind.Array } rules:
                    AddRules(rules, theme);
                    break;
                case { ValueKind: JsonValueKind.Object } rulesRoot:
                    AddRules(rulesRoot, SettingsKey, theme);
                    AddRules(rulesRoot, TokenColorsKey, theme);
                    break;
            }
        } else {
            AddRules(root, TokenColorsKey, theme);
        }
    }

    /// <summary>Adds the rules in <paramref name="root"/>'s array <paramref name="key"/>, if it has one.</summary>
    private static void AddRules(JsonElement root, string key, FoldedTheme theme) {
        if (root.TryGetProperty(key, out var rules) && rules.ValueKind == JsonValueKind.Array) {
            AddRules(rules, theme);
        }
    }

    /// <summary>Adds each rule of <paramref name="rules"/> that has settings.</summary>
    private static void AddRules(JsonElement rules, FoldedTheme theme) {
        foreach (var rule in rules.EnumerateArray()) {
            if (rule.ValueKind == JsonValueKind.Object
                && rule.TryGetProperty(SettingsKey, out var settings)
                && settings.ValueKind == JsonValueKind.Object) {
                // Cloned: the document it comes from is disposed once read.
                theme.Rules.Add(rule.Clone());
            }
        }
    }

    /// <summary>Whether <paramref name="root"/> is a color theme: an object with colors, rules or an include.</summary>
    private static bool IsTheme(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && (root.TryGetProperty(ColorsKey, out JsonElement _)
            || root.TryGetProperty(TokenColorsKey, out JsonElement _)
            || root.TryGetProperty(SettingsKey, out JsonElement _)
            || root.TryGetProperty(IncludeKey, out JsonElement _));

    /// <summary>
    /// The JSON at <paramref name="location"/>, comments and trailing commas allowed, as a root
    /// element that outlives its document; null when there's no file there or it isn't JSON.
    /// </summary>
    private static JsonElement? ReadJson(string location, Func<string, string?> read) {
        if (read(location) is not { } text) {
            return null;
        }

        try {
            using var document = JsonDocument.Parse(text, VsixPackage.JsonOptions);
            return document.RootElement.Clone();
        } catch (JsonException) {
            return null;
        }
    }

    /// <summary>The string <paramref name="element"/> holds as <paramref name="key"/>, or null.</summary>
    private static string? StringOf(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The message for a file that isn't a theme.</summary>
    private static InvalidDataException NotATheme(string shownName) =>
        // TRANSLATORS: {0} is a file's name.
        new(_("{0} isn't a VS Code color theme.", shownName));

    /// <summary>Proves <paramref name="theme"/> and writes it to the folder as <paramref name="name"/>.</summary>
    private void Write(string name, FoldedTheme theme, string shownName) =>
        WriteFile(FileNameOf(name), ToJson(name, theme, shownName));

    /// <summary>
    /// <paramref name="theme"/> as one strict JSON file, named <paramref name="name"/>, once
    /// TextMateSharp has read it back.
    /// </summary>
    /// <exception cref="InvalidDataException">The name is a bundled theme's, or TextMateSharp can't read the theme.</exception>
    private byte[] ToJson(string name, FoldedTheme theme, string shownName) {
        if (isNameTaken(name)) {
            // TRANSLATORS: {0} is a theme's name.
            throw new InvalidDataException(_("There's already a theme named {0}.", name));
        }

        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, WriterOptions)) {
            writer.WriteStartObject();
            writer.WriteString(NameKey, name);
            writer.WriteStartObject(ColorsKey);
            foreach (var (key, value) in theme.Colors) {
                writer.WriteString(key, value);
            }

            writer.WriteEndObject();
            writer.WriteStartArray(TokenColorsKey);
            foreach (var rule in theme.Rules) {
                WriteRule(writer, rule);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        var json = stream.ToArray();
        return ReadBack(json) is null ? throw NotATheme(shownName) : json;
    }

    /// <summary>The colors of the theme <paramref name="json"/> holds, as TextMateSharp reads it, or null when it can't.</summary>
    private ThemeColors? ReadBack(byte[] json) {
        try {
            using MemoryStream read = new(json, writable: false);
            return new ThemeColors(grammars.ReadTheme(read));
        } catch (Exception error) when (error is not OutOfMemoryException) {
            return null;
        }
    }

    /// <summary>
    /// Writes <paramref name="rule"/> with only what TextMateSharp reads: its scope, a string or an
    /// array of strings, and its settings' foreground, background and font style, each a string.
    /// </summary>
    private static void WriteRule(Utf8JsonWriter writer, JsonElement rule) {
        writer.WriteStartObject();
        if (rule.TryGetProperty(ScopeKey, out var scope)) {
            if (scope.ValueKind == JsonValueKind.String) {
                writer.WriteString(ScopeKey, scope.GetString());
            } else if (scope.ValueKind == JsonValueKind.Array) {
                writer.WriteStartArray(ScopeKey);
                foreach (var item in scope.EnumerateArray()) {
                    if (item.ValueKind == JsonValueKind.String) {
                        writer.WriteStringValue(item.GetString());
                    }
                }

                writer.WriteEndArray();
            }
        }

        var settings = rule.GetProperty(SettingsKey);
        writer.WriteStartObject(SettingsKey);
        foreach (var key in (string[])[ForegroundKey, BackgroundKey, FontStyleKey]) {
            if (StringOf(settings, key) is { } value) {
                writer.WriteString(key, value);
            }
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes <paramref name="json"/> to the file <paramref name="fileName"/> in the folder, through a
    /// temporary file beside it renamed into place (<see cref="SafeFileWriter"/>), so a theme read at
    /// the same time is never half written.
    /// </summary>
    private void WriteFile(string fileName, byte[] json) =>
        SafeFileWriter.Write(Path.Combine(folder, fileName), json);
}
