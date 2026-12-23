using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Stilion.Services.Configuration;

/// <summary>The <c>editor</c> section of <c>settings.json</c>.</summary>
internal sealed record EditorSettings {
    /// <summary>The default <see cref="FontFace"/>.</summary>
    public const string DefaultFontFace = "Cascadia Mono";

    /// <summary>
    /// The face the editor uses when <see cref="FontFace"/> isn't installed: Cascadia Mono comes with
    /// recent Windows only, Consolas with every version Stilion runs on.
    /// </summary>
    public const string FallbackFontFace = "Consolas";

    /// <summary>The default <see cref="FontSize"/>, in points.</summary>
    public const int DefaultFontSize = 11;

    /// <summary>The default <see cref="LargeFileLimitMegabytes"/>.</summary>
    public const int DefaultLargeFileLimitMegabytes = 5;

    /// <summary>The editor's font face.</summary>
    public string FontFace { get; set; } = DefaultFontFace;

    /// <summary>The editor's font size, in points; above zero.</summary>
    public int FontSize { get; set; } = DefaultFontSize;

    /// <summary>Whether new tabs wrap long lines.</summary>
    public bool WordWrap { get; set; }

    /// <summary>Files larger than this, in megabytes, open without coloring; above zero.</summary>
    public int LargeFileLimitMegabytes { get; set; } = DefaultLargeFileLimitMegabytes;

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
