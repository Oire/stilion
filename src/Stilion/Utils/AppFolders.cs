using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Utils;

/// <summary>
/// The folders Stilion keeps its files in: the settings folder, <c>%APPDATA%\Oire\Stilion</c>, which
/// roams with the user, and the local folder, <c>%LOCALAPPDATA%\Oire\Stilion</c>, which stays on the
/// machine. Each folder is created when it's first asked for, but a tool's (<see cref="GetToolFolder"/>).
/// </summary>
internal sealed class AppFolders {
    private const string LogsFolderName = "logs";
    private const string SessionFolderName = "session";
    private const string UpdatesFolderName = "updates";
    private const string ToolsFolderName = "tools";
    private const string ThemesFolderName = "themes";
    private const string GrammarsFolderName = "grammars";

    private readonly string settingsPath;
    private readonly string localPath;

    /// <summary>The folders under two roots; tests give a temporary folder.</summary>
    /// <param name="roamingRoot">Where the settings folder goes, <c>%APPDATA%</c> for the user.</param>
    /// <param name="localRoot">Where the local folder goes, <c>%LOCALAPPDATA%</c> for the user.</param>
    public AppFolders(string roamingRoot, string localRoot) {
        ArgumentException.ThrowIfNullOrEmpty(roamingRoot);
        ArgumentException.ThrowIfNullOrEmpty(localRoot);

        settingsPath = Path.Combine(roamingRoot, App.ManufacturerNameShort, App.Name);
        localPath = Path.Combine(localRoot, App.ManufacturerNameShort, App.Name);
    }

    /// <summary>The user's folders, under <c>%APPDATA%</c> and <c>%LOCALAPPDATA%</c>.</summary>
    public static AppFolders ForUser() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
    );

    /// <summary>
    /// The folders of a check run (<c>--smoke</c>, <c>--measure-coloring</c>, <c>--measure-search</c>), both under
    /// the temporary folder the run already writes its failure to, so a check never touches the user's
    /// files.
    /// </summary>
    public static AppFolders ForCheckRun() => new(Path.GetTempPath(), Path.GetTempPath());

    /// <summary>The settings folder, <c>%APPDATA%\Oire\Stilion</c>, which holds <c>settings.json</c>.</summary>
    public string Settings => Created(settingsPath);

    /// <summary>The local folder, <c>%LOCALAPPDATA%\Oire\Stilion</c>.</summary>
    public string Local => Created(localPath);

    /// <summary>The log files, in the local folder: they belong to this machine.</summary>
    public string Logs => Created(Path.Combine(localPath, LogsFolderName));

    /// <summary>The session and the hot-exit backups, in the local folder: they belong to this machine.</summary>
    public string Session => Created(Path.Combine(localPath, SessionFolderName));

    /// <summary>
    /// The installers of updates, each in a folder of its own while it's needed, in the local folder: they belong to
    /// this machine.
    /// </summary>
    public string Updates => Created(Path.Combine(localPath, UpdatesFolderName));

    /// <summary>
    /// The folder of one version of a tool Stilion downloads, such as <c>tools\ripgrep\16.0.0</c>, in the local folder:
    /// it belongs to this machine. It isn't created: it's there once the tool is, whole.
    /// </summary>
    public string GetToolFolder(string tool, string version) {
        ArgumentException.ThrowIfNullOrEmpty(tool);
        ArgumentException.ThrowIfNullOrEmpty(version);

        return Path.Combine(localPath, ToolsFolderName, tool, version);
    }

    /// <summary>
    /// The themes the user imported, in the settings folder: like the settings, they are the user's
    /// choice and roam with them.
    /// </summary>
    public string Themes => Created(Path.Combine(settingsPath, ThemesFolderName));

    /// <summary>
    /// The grammars the user imported, in the settings folder: like the settings, they are the
    /// user's choice and roam with them.
    /// </summary>
    public string Grammars => Created(Path.Combine(settingsPath, GrammarsFolderName));

    /// <summary>Creates <paramref name="path"/> if it's missing, and returns it.</summary>
    private static string Created(string path) {
        Directory.CreateDirectory(path);

        return path;
    }
}
