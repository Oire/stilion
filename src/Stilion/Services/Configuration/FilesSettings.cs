using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Stilion.Services.Configuration;

/// <summary>The <c>files</c> section of <c>settings.json</c>.</summary>
internal sealed record FilesSettings {
    /// <summary>The default <see cref="AutoSaveDelayMilliseconds"/>.</summary>
    public const int DefaultAutoSaveDelayMilliseconds = 1000;

    /// <summary>
    /// The shortest <see cref="AutoSaveDelayMilliseconds"/> the Settings dialog takes, and files save
    /// themselves after: shorter, a file would be written at almost every key.
    /// </summary>
    public const int MinimumAutoSaveDelayMilliseconds = 100;

    /// <summary>
    /// The longest <see cref="AutoSaveDelayMilliseconds"/> the Settings dialog takes, and files wait:
    /// a minute, past which hot exit and saving on focus change serve better.
    /// </summary>
    public const int MaximumAutoSaveDelayMilliseconds = 60_000;

    /// <summary>The default <see cref="Excludes"/>, VS Code's <c>files.exclude</c>.</summary>
    public static IReadOnlyList<string> DefaultExcludes { get; } =
        Array.AsReadOnly(["**/.git", "**/.svn", "**/.hg", "**/CVS", "**/.DS_Store", "**/Thumbs.db"]);

    /// <summary>What the explorer, searches and Quick Open hide besides <c>.gitignore</c>, as git patterns.</summary>
    public IReadOnlyList<string> Excludes { get; set; } = DefaultExcludes;

    /// <summary>Whether a search in the folder's files starts by itself as the user types what to search for.</summary>
    public bool SearchAsYouType { get; set; } = true;

    /// <summary>Whether sending a file or folder to the Recycle Bin asks first.</summary>
    public bool ConfirmDelete { get; set; } = true;

    /// <summary>When files save themselves.</summary>
    public AutoSaveMode AutoSave { get; set; } = AutoSaveMode.Off;

    /// <summary>
    /// How long after the last change a file saves itself, in milliseconds, with
    /// <see cref="AutoSaveMode.AfterDelay"/>; above zero, and taken as
    /// <see cref="MinimumAutoSaveDelayMilliseconds"/> to <see cref="MaximumAutoSaveDelayMilliseconds"/>.
    /// </summary>
    public int AutoSaveDelayMilliseconds { get; set; } = DefaultAutoSaveDelayMilliseconds;

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
