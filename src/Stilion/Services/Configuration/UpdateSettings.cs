using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Stilion.Services.Configuration;

/// <summary>The <c>updates</c> section of <c>settings.json</c>.</summary>
internal sealed record UpdateSettings {
    /// <summary>Whether Stilion looks for a new version by itself, once a day.</summary>
    public bool CheckAutomatically { get; set; } = true;

    /// <summary>
    /// The version the user chose to skip, such as 1.0.0.250, which Stilion no longer tells of by itself; empty for
    /// none. Help, Check for Updates still offers it.
    /// </summary>
    public string SkippedVersion { get; set; } = String.Empty;

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
