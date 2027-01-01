using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Stilion.Services.Configuration;

/// <summary>
/// Everything <c>settings.json</c> holds, one record per section. A property missing from the file
/// takes the default written here; a section or value that's null or out of range is put back to its
/// default by <see cref="SettingsService"/>; and what the file holds that this version doesn't know,
/// a section or a property in one, is kept and written back, so a later version's settings survive.
/// </summary>
/// <remarks>
/// The properties have setters rather than <c>init</c> on purpose: System.Text.Json's source generator
/// sets every <c>init</c> property when it creates a record, so a property missing from the file would
/// get <c>false</c> or null instead of its default. Treat a loaded instance as read-only all the same:
/// make changes with <c>with</c> and hand them to <see cref="SettingsService.Update"/>.
/// </remarks>
internal sealed record AppSettings {
    /// <summary>The interface language and the Ctrl+Tab order.</summary>
    public GeneralSettings General { get; set; } = new();

    /// <summary>The editor's font, word wrap and the large-file limit.</summary>
    public EditorSettings Editor { get; set; } = new();

    /// <summary>The theme.</summary>
    public AppearanceSettings Appearance { get; set; } = new();

    /// <summary>What the explorer and searches hide, deleting, and saving automatically.</summary>
    public FilesSettings Files { get; set; } = new();

    /// <summary>Windows notifications.</summary>
    public NotificationSettings Notifications { get; set; } = new();

    /// <summary>Looking for a new version of Stilion.</summary>
    public UpdateSettings Updates { get; set; } = new();

    /// <summary>The folders and files opened lately.</summary>
    public RecentSettings Recent { get; set; } = new();

    /// <summary>The sections this version doesn't know, written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
