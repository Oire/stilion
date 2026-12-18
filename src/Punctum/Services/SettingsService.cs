using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Oire.Punctum.Services.Configuration;
using Oire.Punctum.Utils;
using Serilog;

namespace Oire.Punctum.Services;

/// <summary>
/// Reads and writes <c>settings.json</c> in the settings folder. It shows no interface: problems are
/// logged, and Punctum goes on with the defaults.
/// </summary>
/// <remarks>
/// A missing file gives the defaults. A file that doesn't parse is renamed to <c>settings.json.bad</c>
/// and the defaults are used; the next save writes a new file. A file that exists but can't be read, or
/// a broken one that can't be set aside, is never overwritten in that session. Saving goes through a
/// temporary file in the same folder, renamed over the old one, so a crash while saving leaves the
/// previous file whole. A section or value that's null or out of range is put back to its default.
/// </remarks>
internal sealed class SettingsService {
    /// <summary>The settings file's name, in <see cref="AppFolders.Settings"/>.</summary>
    public const string FileName = "settings.json";

    /// <summary>What a file that doesn't parse is renamed with: <c>settings.json.bad</c>.</summary>
    public const string BrokenFileSuffix = ".bad";

    private const string TemporaryFileSuffix = ".tmp";

    private readonly ILogger logger;
    private readonly Lock gate = new();
    private AppSettings current = new();
    private bool savesBlocked;

    /// <param name="folders">Where <c>settings.json</c> lives: <see cref="AppFolders.Settings"/>.</param>
    /// <param name="logger">Where problems are logged; Serilog's shared logger when null.</param>
    public SettingsService(AppFolders folders, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(folders);

        FilePath = Path.Combine(folders.Settings, FileName);
        this.logger = (logger ?? Log.Logger).ForContext<SettingsService>();
    }

    /// <summary>
    /// Raised after <see cref="Update"/> put new values in force, once for each section whose values
    /// changed, on the thread that called it.
    /// </summary>
    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>The settings file.</summary>
    public string FilePath { get; }

    /// <summary>The settings in force: the defaults until <see cref="Load"/> runs.</summary>
    public AppSettings Current {
        get {
            lock (gate) {
                return current;
            }
        }
    }

    /// <summary>
    /// Reads the settings file and puts what it holds in force; raises no <see cref="Changed"/>. A missing
    /// file gives the defaults; a broken one is set aside as <c>settings.json.bad</c> and gives the defaults.
    /// </summary>
    /// <returns>The settings now in force.</returns>
    public AppSettings Load() {
        lock (gate) {
            savesBlocked = false;
            current = Read();

            return current;
        }
    }

    /// <summary>Writes <see cref="Current"/> to the settings file.</summary>
    /// <returns>Whether it was written; a failure is logged.</returns>
    public bool Save() {
        lock (gate) {
            return SaveLocked();
        }
    }

    /// <summary>
    /// Puts <paramref name="settings"/> in force, saves them, and raises <see cref="Changed"/> for each
    /// section that changed. They stay in force even when saving fails.
    /// </summary>
    /// <returns>Whether they were written; a failure is logged.</returns>
    public bool Update(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings previous;
        bool saved;

        lock (gate) {
            previous = current;
            current = Normalize(settings, logger);
            saved = SaveLocked();
            settings = current;
        }

        foreach (var section in ChangedSections(previous, settings)) {
            Changed?.Invoke(this, new SettingsChangedEventArgs(section));
        }

        return saved;
    }

    /// <summary>
    /// <paramref name="settings"/> with every null section or value, every number out of range and every
    /// enum value no member has put back to its default; each put back is logged.
    /// </summary>
    internal static AppSettings Normalize(AppSettings settings, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(settings);

        List<string> fixes = [];
        GeneralSettings defaultGeneral = new();
        EditorSettings defaultEditor = new();
        AppearanceSettings defaultAppearance = new();
        FilesSettings defaultFiles = new();
        var general = settings.General ?? Fixed(defaultGeneral, "general", fixes);
        var editor = settings.Editor ?? Fixed(defaultEditor, "editor", fixes);
        var appearance = settings.Appearance ?? Fixed(defaultAppearance, "appearance", fixes);
        var files = settings.Files ?? Fixed(defaultFiles, "files", fixes);
        var recent = settings.Recent ?? Fixed(new RecentSettings(), "recent", fixes);

        var normalized = settings with {
            General = general with {
                InterfaceLanguage = general.InterfaceLanguage
                    ?? Fixed(defaultGeneral.InterfaceLanguage, "general.interfaceLanguage", fixes),
                CtrlTabOrder = Enum.IsDefined(general.CtrlTabOrder)
                    ? general.CtrlTabOrder
                    : Fixed(defaultGeneral.CtrlTabOrder, "general.ctrlTabOrder", fixes),
            },
            Editor = editor with {
                FontFace = String.IsNullOrWhiteSpace(editor.FontFace)
                    ? Fixed(defaultEditor.FontFace, "editor.fontFace", fixes)
                    : editor.FontFace,
                FontSize = AboveZero(editor.FontSize, defaultEditor.FontSize, "editor.fontSize", fixes),
                LargeFileLimitMegabytes = AboveZero(
                    editor.LargeFileLimitMegabytes,
                    defaultEditor.LargeFileLimitMegabytes,
                    "editor.largeFileLimitMegabytes",
                    fixes
                ),
            },
            Appearance = appearance with {
                ThemeMode = Enum.IsDefined(appearance.ThemeMode)
                    ? appearance.ThemeMode
                    : Fixed(defaultAppearance.ThemeMode, "appearance.themeMode", fixes),
                LightTheme = Named(appearance.LightTheme, defaultAppearance.LightTheme, "appearance.lightTheme", fixes),
                DarkTheme = Named(appearance.DarkTheme, defaultAppearance.DarkTheme, "appearance.darkTheme", fixes),
                FixedTheme = Named(appearance.FixedTheme, defaultAppearance.FixedTheme, "appearance.fixedTheme", fixes),
            },
            Files = files with {
                Excludes = NormalizeExcludes(files.Excludes, fixes),
                AutoSave = Enum.IsDefined(files.AutoSave)
                    ? files.AutoSave
                    : Fixed(defaultFiles.AutoSave, "files.autoSave", fixes),
                AutoSaveDelayMilliseconds = AboveZero(
                    files.AutoSaveDelayMilliseconds,
                    defaultFiles.AutoSaveDelayMilliseconds,
                    "files.autoSaveDelayMilliseconds",
                    fixes
                ),
            },
            Recent = recent with {
                Folders = NormalizePaths(recent.Folders, "recent.folders", fixes),
                Files = NormalizePaths(recent.Files, "recent.files", fixes),
            },
        };

        if (fixes.Count > 0) {
            (logger ?? Log.Logger).Warning("Settings put back to their defaults: {Settings}", fixes);
        }

        return normalized;
    }

    /// <summary>The sections whose values differ between <paramref name="before"/> and <paramref name="after"/>.</summary>
    /// <remarks>
    /// Compared as the JSON each writes, not with the records' own equality, which compares lists and
    /// the unknown properties by reference: a list made again with the same patterns is no change.
    /// </remarks>
    private static List<SettingsSection> ChangedSections(AppSettings before, AppSettings after) {
        var json = SettingsJsonContext.Readable;
        List<SettingsSection> changed = [];

        if (!SameJson(before.General, after.General, json.GeneralSettings)) {
            changed.Add(SettingsSection.General);
        }

        if (!SameJson(before.Editor, after.Editor, json.EditorSettings)) {
            changed.Add(SettingsSection.Editor);
        }

        if (!SameJson(before.Appearance, after.Appearance, json.AppearanceSettings)) {
            changed.Add(SettingsSection.Appearance);
        }

        if (!SameJson(before.Files, after.Files, json.FilesSettings)) {
            changed.Add(SettingsSection.Files);
        }

        if (!SameJson(before.Recent, after.Recent, json.RecentSettings)) {
            changed.Add(SettingsSection.Recent);
        }

        return changed;
    }

    private static bool SameJson<T>(T first, T second, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.SerializeToUtf8Bytes(first, typeInfo).AsSpan()
            .SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(second, typeInfo));

    /// <summary>The settings in the file, or the defaults when there's none or it can't be used.</summary>
    private AppSettings Read() {
        byte[] bytes;

        try {
            bytes = File.ReadAllBytes(FilePath);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
            logger.Information("No settings file at {Path}; using the defaults", FilePath);

            return new AppSettings();
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.Error(
                ex,
                "Couldn't read the settings file {Path}; using the defaults, and it won't be overwritten",
                FilePath
            );
            savesBlocked = true;

            return new AppSettings();
        }

        AppSettings? read;

        try {
            read = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Readable.AppSettings);
        } catch (JsonException ex) {
            logger.Error(ex, "The settings file {Path} doesn't parse", FilePath);
            read = null;
        }

        if (read is null) {
            SetBrokenFileAside();

            return new AppSettings();
        }

        return Normalize(read, logger);
    }

    /// <summary>Renames a file that doesn't parse to <c>settings.json.bad</c>, replacing an older one.</summary>
    private void SetBrokenFileAside() {
        var brokenPath = FilePath + BrokenFileSuffix;

        try {
            File.Move(FilePath, brokenPath, overwrite: true);
            logger.Warning("The broken settings file is kept as {BrokenPath}; using the defaults", brokenPath);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.Error(
                ex,
                "Couldn't rename the broken settings file {Path} to {BrokenPath}; using the defaults, "
                    + "and it won't be overwritten",
                FilePath,
                brokenPath
            );
            savesBlocked = true;
        }
    }

    /// <summary>
    /// Writes <see cref="current"/> to a temporary file beside the settings file, flushed to the disk,
    /// then renames it over the settings file; a failure leaves the previous file whole and no
    /// temporary file behind.
    /// </summary>
    private bool SaveLocked() {
        if (savesBlocked) {
            logger.Warning("The settings weren't saved: {Path} couldn't be read, so it's left alone", FilePath);

            return false;
        }

        var temporaryPath = $"{FilePath}.{Guid.NewGuid():N}{TemporaryFileSuffix}";

        try {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(current, SettingsJsonContext.Readable.AppSettings);

            using (FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, FilePath, overwrite: true);

            return true;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.Error(ex, "Couldn't save the settings to {Path}", FilePath);
            DeleteTemporaryFile(temporaryPath);

            return false;
        }
    }

    private void DeleteTemporaryFile(string temporaryPath) {
        try {
            File.Delete(temporaryPath);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.Warning(ex, "Couldn't delete the temporary settings file {Path}", temporaryPath);
        }
    }

    /// <summary>The patterns, without null or empty ones; the defaults when there's no list at all.</summary>
    private static IReadOnlyList<string> NormalizeExcludes(IReadOnlyList<string>? excludes, List<string> fixes) {
        if (excludes is null) {
            return Fixed(FilesSettings.DefaultExcludes, "files.excludes", fixes);
        }

        if (excludes.All(static pattern => !String.IsNullOrWhiteSpace(pattern))) {
            return excludes;
        }

        fixes.Add("files.excludes");

        return excludes.Where(static pattern => !String.IsNullOrWhiteSpace(pattern)).ToList();
    }

    /// <summary>The paths, without null or empty ones; none when there's no list at all.</summary>
    private static IReadOnlyList<string> NormalizePaths(IReadOnlyList<string>? paths, string name, List<string> fixes) {
        if (paths is null) {
            return Fixed<IReadOnlyList<string>>([], name, fixes);
        }

        if (paths.All(static path => !String.IsNullOrWhiteSpace(path))) {
            return paths;
        }

        fixes.Add(name);

        return paths.Where(static path => !String.IsNullOrWhiteSpace(path)).ToList();
    }

    private static string Named(string? value, string defaultValue, string name, List<string> fixes) =>
        String.IsNullOrWhiteSpace(value) ? Fixed(defaultValue, name, fixes) : value;

    private static int AboveZero(int value, int defaultValue, string name, List<string> fixes) =>
        value > 0 ? value : Fixed(defaultValue, name, fixes);

    private static T Fixed<T>(T value, string name, List<string> fixes) {
        fixes.Add(name);

        return value;
    }
}
