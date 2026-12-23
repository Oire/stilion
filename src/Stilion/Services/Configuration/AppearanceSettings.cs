using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Stilion.Services.Configuration;

/// <summary>The <c>appearance</c> section of <c>settings.json</c>.</summary>
internal sealed record AppearanceSettings {
    /// <summary>The default <see cref="LightTheme"/>.</summary>
    public const string DefaultLightTheme = "Light+";

    /// <summary>The default <see cref="DarkTheme"/> and <see cref="FixedTheme"/>.</summary>
    public const string DefaultDarkTheme = "Dark+";

    /// <summary>How the theme is chosen.</summary>
    public ThemeMode ThemeMode { get; set; } = ThemeMode.FollowWindows;

    /// <summary>The theme's name when Windows is light and <see cref="ThemeMode"/> follows it.</summary>
    public string LightTheme { get; set; } = DefaultLightTheme;

    /// <summary>The theme's name when Windows is dark and <see cref="ThemeMode"/> follows it.</summary>
    public string DarkTheme { get; set; } = DefaultDarkTheme;

    /// <summary>The theme's name when <see cref="ThemeMode"/> is <see cref="ThemeMode.Fixed"/>.</summary>
    public string FixedTheme { get; set; } = DefaultDarkTheme;

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
