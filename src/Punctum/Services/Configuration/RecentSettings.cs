using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Punctum.Services.Configuration;

/// <summary>
/// The <c>recent</c> section of <c>settings.json</c>: the folders and files opened lately, which
/// File, Open Recent lists, each the most recent first.
/// </summary>
internal sealed record RecentSettings {
    /// <summary>The folders opened lately, full paths, the most recent first.</summary>
    public IReadOnlyList<string> Folders { get; set; } = [];

    /// <summary>The files opened lately, full paths, the most recent first.</summary>
    public IReadOnlyList<string> Files { get; set; } = [];

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
