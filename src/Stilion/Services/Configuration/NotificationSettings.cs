using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Stilion.Services.Configuration;

/// <summary>The <c>notifications</c> section of <c>settings.json</c>.</summary>
internal sealed record NotificationSettings {
    /// <summary>
    /// Whether a notification posted while another application is in use comes as a Windows notification, rather
    /// than being announced.
    /// </summary>
    public bool Toasts { get; set; } = true;

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
