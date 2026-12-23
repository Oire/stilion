using System.Text.Json;
using Oire.Stilion.Services.Configuration;
using Serilog;
using TextMateSharp.Grammars;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Coloring;

/// <summary>
/// The color themes the editor can be shown in: those bundled with <c>TextMateSharp.Grammars</c>
/// (Light+, Dark+, the high contrast pair and the rest) and those the user imported into the themes
/// folder (<see cref="Import"/>). Picks the theme for the settings and what Windows shows
/// (<see cref="Choose"/>), and keeps each theme loaded once.
/// </summary>
/// <remarks>
/// <para>
/// Following Windows, the editor takes the light theme or the dark theme the settings name, as
/// applications are light or dark. In high contrast it takes the system's window text and window
/// colors, and its token colors from the bundled high contrast theme that matches the window color,
/// light or dark; a token color whose contrast ratio against the window color is under
/// <see cref="MinimumContrast"/> becomes the window text color. A fixed theme is shown whatever
/// Windows shows. A name no theme has, such as an imported theme's whose file went, gives the default
/// theme in its place.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class ThemeCatalog {
    /// <summary>
    /// The lowest contrast ratio a token color keeps in high contrast: WCAG 2.2's for text, at level
    /// AA (success criterion 1.4.3).
    /// </summary>
    public const double MinimumContrast = 4.5;

    /// <summary>The name of the bundled light high contrast theme.</summary>
    public const string LightHighContrastName = "Light High Contrast";

    /// <summary>The name of the bundled dark high contrast theme.</summary>
    public const string DarkHighContrastName = "Dark High Contrast";

    /// <summary>The bundled themes, by the name the settings keep, as VS Code names most of them.</summary>
    private static readonly (ThemeName Theme, string Name)[] BundledNames = [
        (ThemeName.LightPlus, AppearanceSettings.DefaultLightTheme),
        (ThemeName.DarkPlus, AppearanceSettings.DefaultDarkTheme),
        (ThemeName.Light, "Light (Visual Studio)"),
        (ThemeName.Dark, "Dark (Visual Studio)"),
        (ThemeName.HighContrastLight, LightHighContrastName),
        (ThemeName.HighContrastDark, DarkHighContrastName),
        (ThemeName.Abbys, "Abyss"),
        (ThemeName.AtomOneDark, "Atom One Dark"),
        (ThemeName.AtomOneLight, "Atom One Light"),
        (ThemeName.DimmedMonokai, "Monokai Dimmed"),
        (ThemeName.Dracula, "Dracula"),
        (ThemeName.KimbieDark, "Kimbie Dark"),
        (ThemeName.Monokai, "Monokai"),
        (ThemeName.OneDark, "One Dark"),
        (ThemeName.QuietLight, "Quiet Light"),
        (ThemeName.Red, "Red"),
        (ThemeName.SolarizedDark, "Solarized Dark"),
        (ThemeName.SolarizedLight, "Solarized Light"),
        (ThemeName.TomorrowNightBlue, "Tomorrow Night Blue"),
        (ThemeName.VisualStudioDark, "Visual Studio Dark"),
        (ThemeName.VisualStudioLight, "Visual Studio Light"),
    ];

    private readonly GrammarCatalog grammars;
    private readonly string? importedFolder;
    private readonly ILogger logger;
    private readonly List<ColorTheme> bundled;
    private readonly Dictionary<string, ThemeColors> loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Name, int Foreground, int Background), ThemeColors> highContrast = [];
    private List<ColorTheme> themes = [];

    /// <summary>Lists the bundled themes, and those imported into <paramref name="importedFolder"/>.</summary>
    /// <param name="grammars">Reads the themes.</param>
    /// <param name="importedFolder">The themes folder, or null when it couldn't be made: then nothing can be imported.</param>
    /// <param name="logger">Where themes that can't be read are logged; the app's logger when null.</param>
    public ThemeCatalog(GrammarCatalog grammars, string? importedFolder, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(grammars);

        this.grammars = grammars;
        this.importedFolder = importedFolder;
        this.logger = (logger ?? Log.Logger).ForContext<ThemeCatalog>();
        bundled = [.. BundledNames.Select(entry => new ColorTheme(entry.Name, DisplayNameOf(entry.Theme, entry.Name), entry.Theme, null))];
        ListThemes();
    }

    /// <summary>Every theme, bundled and imported, by the name shown, in alphabetical order.</summary>
    public IReadOnlyList<ColorTheme> Themes => themes;

    /// <summary>Whether themes can be imported: the themes folder is there.</summary>
    public bool CanImport => importedFolder is not null;

    /// <summary>The theme named <paramref name="name"/>, case ignored, or null when none is.</summary>
    public ColorTheme? Find(string name) {
        ArgumentNullException.ThrowIfNull(name);

        return themes.FirstOrDefault(theme => String.Equals(theme.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The colors of <paramref name="theme"/>, loaded the first time they're asked for and kept, so
    /// every editor shown in it shares them.
    /// </summary>
    /// <exception cref="InvalidDataException">An imported theme's file can't be read as a theme.</exception>
    /// <exception cref="IOException">An imported theme's file couldn't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">An imported theme's file can't be opened.</exception>
    public ThemeColors Load(ColorTheme theme) {
        ArgumentNullException.ThrowIfNull(theme);

        if (!loaded.TryGetValue(theme.Name, out var colors)) {
            colors = new ThemeColors(ReadTheme(theme));
            loaded.Add(theme.Name, colors);
        }

        return colors;
    }

    /// <summary>
    /// The colors the editor is shown in, for <paramref name="appearance"/> and what
    /// <paramref name="system"/> says Windows shows, as the remarks above say. The same theme gives
    /// the same colors each time, so an editor shown in them already needn't be colored again.
    /// </summary>
    public ThemeColors Choose(AppearanceSettings appearance, SystemTheme system) {
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(system);

        if (appearance.ThemeMode == ThemeMode.FollowWindows && system.Kind == SystemThemeKind.HighContrast) {
            return ChooseHighContrast(system);
        }

        var (name, fallback) = appearance.ThemeMode switch {
            ThemeMode.FollowWindows when system.Kind == SystemThemeKind.Dark =>
                (appearance.DarkTheme, AppearanceSettings.DefaultDarkTheme),
            ThemeMode.FollowWindows => (appearance.LightTheme, AppearanceSettings.DefaultLightTheme),
            _ => (appearance.FixedTheme, AppearanceSettings.DefaultDarkTheme),
        };

        return TryLoad(name) ?? TryLoad(fallback) ?? grammars.LoadTheme(ThemeName.LightPlus);
    }

    /// <summary>
    /// Imports the VS Code theme file or extension package at <paramref name="path"/> into the
    /// themes folder (<see cref="ThemeImporter"/>), and lists what it imported.
    /// </summary>
    /// <returns>The names of the themes imported.</returns>
    /// <exception cref="InvalidOperationException">The themes folder isn't there (<see cref="CanImport"/>).</exception>
    /// <exception cref="InvalidDataException">The file can't be imported; the message says why, for the user.</exception>
    /// <exception cref="IOException">A file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written.</exception>
    public IReadOnlyList<string> Import(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (importedFolder is null) {
            throw new InvalidOperationException("The themes folder isn't there, so nothing can be imported.");
        }

        ThemeImporter importer = new(grammars, importedFolder, IsBundledName);
        var names = importer.Import(path);
        foreach (var name in names) {
            // Imported again, it may have changed.
            loaded.Remove(name);
        }

        ListThemes();
        return names;
    }

    /// <summary>
    /// Lists the themes folder again, for themes another window imported, and says whether the themes
    /// listed changed. Each theme loaded stays loaded.
    /// </summary>
    public bool Refresh() {
        var before = themes;
        ListThemes();
        return !before.SequenceEqual(themes);
    }

    /// <summary>The name the theme menu shows for a bundled theme, translated where it says what the theme is.</summary>
    private static string DisplayNameOf(ThemeName theme, string name) => theme switch {
        // TRANSLATORS: A color theme's name; Visual Studio is a program's name.
        ThemeName.Light => _("Light (Visual Studio)"),
        // TRANSLATORS: A color theme's name; Visual Studio is a program's name.
        ThemeName.Dark => _("Dark (Visual Studio)"),
        // TRANSLATORS: A color theme's name, as in VS Code.
        ThemeName.HighContrastLight => _("Light High Contrast"),
        // TRANSLATORS: A color theme's name, as in VS Code.
        ThemeName.HighContrastDark => _("Dark High Contrast"),
        _ => name,
    };

    /// <summary>Whether a bundled theme has the name <paramref name="name"/>, case ignored.</summary>
    private bool IsBundledName(string name) =>
        bundled.Any(theme => String.Equals(theme.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The high contrast colors: the system's window text and window colors, with the token colors
    /// of the bundled high contrast theme that is light or dark as the window color is.
    /// </summary>
    private ThemeColors ChooseHighContrast(SystemTheme system) {
        var name = system.IsWindowDark ? DarkHighContrastName : LightHighContrastName;
        var key = (name, system.WindowTextColor, system.WindowColor);
        if (!highContrast.TryGetValue(key, out var colors)) {
            var theme = Find(name) ?? throw new InvalidOperationException($"The theme {name} isn't bundled.");
            colors = new ThemeColors(ReadTheme(theme), system.WindowTextColor, system.WindowColor, MinimumContrast);
            highContrast.Add(key, colors);
        }

        return colors;
    }

    /// <summary>The colors of the theme named <paramref name="name"/>, or null when none is, or it can't be read.</summary>
    private ThemeColors? TryLoad(string name) {
        if (Find(name) is not { } theme) {
            logger.Warning("No theme is named {Theme}; the default is shown", name);
            return null;
        }

        try {
            return Load(theme);
        } catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to read the theme {Theme}; the default is shown", name);
            return null;
        }
    }

    /// <summary>Reads <paramref name="theme"/>, bundled or imported, through TextMateSharp.</summary>
    private TextMateSharp.Themes.Theme ReadTheme(ColorTheme theme) {
        if (theme.Bundled is { } bundledName) {
            return grammars.ReadTheme(bundledName);
        }

        using var stream = File.OpenRead(theme.FilePath!);
        try {
            return grammars.ReadTheme(stream);
        } catch (Exception error) when (error is not (IOException or OutOfMemoryException)) {
            throw new InvalidDataException($"The theme file {theme.FilePath} isn't a theme TextMateSharp reads.", error);
        }
    }

    /// <summary>Lists the bundled themes, then reads the names of those in the themes folder.</summary>
    private void ListThemes() {
        List<ColorTheme> listed = [.. bundled];
        foreach (var theme in ReadImported()) {
            if (listed.Any(other => String.Equals(other.Name, theme.Name, StringComparison.OrdinalIgnoreCase))) {
                logger.Warning("The imported theme {File} is named as another theme is, {Theme}; it's left out", theme.FilePath, theme.Name);
                continue;
            }

            listed.Add(theme);
        }

        listed.Sort((first, second) => String.Compare(first.DisplayName, second.DisplayName, StringComparison.CurrentCultureIgnoreCase));
        themes = listed;
    }

    /// <summary>
    /// The themes in the themes folder, each named by its file's <c>name</c>, as the importer wrote
    /// it. A file that can't be read is logged and left out.
    /// </summary>
    private List<ColorTheme> ReadImported() {
        List<ColorTheme> imported = [];
        if (importedFolder is null) {
            return imported;
        }

        IEnumerable<string> files;
        try {
            files = Directory.EnumerateFiles(importedFolder, "*" + ThemeImporter.ThemeExtension).Order(StringComparer.OrdinalIgnoreCase).ToList();
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to list the imported themes in {Folder}", importedFolder);
            return imported;
        }

        foreach (var file in files) {
            try {
                using var document = JsonDocument.Parse(File.ReadAllText(file), VsixPackage.JsonOptions);
                var name = document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("name", out var value)
                    && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
                if (String.IsNullOrWhiteSpace(name)) {
                    name = Path.GetFileNameWithoutExtension(file);
                }

                imported.Add(new ColorTheme(name, name, null, file));
            } catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) {
                logger.Warning(error, "Unable to read the imported theme {File}; it's left out", file);
            }
        }

        return imported;
    }
}
