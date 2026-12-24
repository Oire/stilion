namespace Oire.Stilion.Engine.Search;

/// <summary>
/// Finds ripgrep's executable, <c>rg.exe</c> on Windows and <c>rg</c> elsewhere. It looks, in this order, at the
/// path in <see cref="PathVariable"/>, beside the running program, in the folder of the copy downloaded on request,
/// where <c>scripts/Get-Ripgrep.ps1</c> puts it in a build from the source, and in the folders of <c>PATH</c>.
/// </summary>
public sealed class RipgrepLocator {
    /// <summary>The environment variable with the full path of the executable to use before any other.</summary>
    public const string PathVariable = "STILION_RG";

    private static readonly string FileName = OperatingSystem.IsWindows() ? "rg.exe" : "rg";

    /// <summary>Where <c>scripts/Get-Ripgrep.ps1</c> puts the executable, from the repository's folder.</summary>
    private static readonly string DevelopmentPath = Path.Combine(
        "artifacts",
        "tools",
        "ripgrep",
        OperatingSystem.IsWindows() ? "win-x64" : "linux-x64",
        FileName
    );

    private readonly string? downloadedFolder;
    private readonly string programFolder;
    private readonly Func<string, string?> readVariable;

    /// <summary>A locator for the running program.</summary>
    /// <param name="downloadedFolder">
    /// The folder of the pinned version's downloaded copy, whether it's there or not; null when nothing is ever
    /// downloaded. A copy of another version is in another folder, so it's never found.
    /// </param>
    public RipgrepLocator(string? downloadedFolder = null)
        : this(downloadedFolder, AppContext.BaseDirectory, Environment.GetEnvironmentVariable) { }

    /// <summary>
    /// A locator for a program in <paramref name="programFolder"/> whose environment variables
    /// <paramref name="readVariable"/> gives, so tests needn't change this process's.
    /// </summary>
    internal RipgrepLocator(string? downloadedFolder, string programFolder, Func<string, string?> readVariable) {
        ArgumentException.ThrowIfNullOrEmpty(programFolder);
        ArgumentNullException.ThrowIfNull(readVariable);

        this.downloadedFolder = downloadedFolder;
        this.programFolder = programFolder;
        this.readVariable = readVariable;
    }

    /// <summary>
    /// Looks for ripgrep now: it may have been downloaded since the last time. It reads the disk, a network's too when
    /// <c>PATH</c> names one, so not on the GUI thread.
    /// </summary>
    public RipgrepLocation Locate() {
        List<string> lookedAt = [];
        foreach (var path in Candidates().Distinct()) {
            lookedAt.Add(path);
            if (File.Exists(path)) {
                return new(path, lookedAt);
            }
        }

        return new(null, lookedAt);
    }

    private IEnumerable<string> Candidates() {
        if (readVariable(PathVariable) is { Length: > 0 } named) {
            yield return Path.GetFullPath(named);
        }

        yield return Path.Combine(programFolder, FileName);

        if (downloadedFolder is not null) {
            yield return Path.Combine(downloadedFolder, FileName);
        }

        // Never at the root of a drive: on Windows every user may make a folder there, and what another user put in it
        // would run as this one.
        for (DirectoryInfo folder = new(programFolder); folder.Parent is not null; folder = folder.Parent) {
            yield return Path.Combine(folder.FullName, DevelopmentPath);
        }

        // Only full paths: "." or an empty entry would be the current folder, which may hold anyone's files.
        foreach (var folder in (readVariable("PATH") ?? String.Empty).Split(Path.PathSeparator)) {
            var unquoted = folder.Trim().Trim('"');
            if (Path.IsPathFullyQualified(unquoted)) {
                yield return Path.Combine(unquoted, FileName);
            }
        }
    }
}
