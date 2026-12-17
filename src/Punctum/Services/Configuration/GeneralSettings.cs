using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Punctum.Services.Configuration;

/// <summary>The <c>general</c> section of <c>settings.json</c>.</summary>
internal sealed record GeneralSettings {
    /// <summary>The <see cref="InterfaceLanguage"/> that follows Windows' display language ("System" in the dialog).</summary>
    public const string SystemLanguage = "";

    /// <summary>The interface language: a code such as <c>fr</c>, or <see cref="SystemLanguage"/>.</summary>
    public string InterfaceLanguage { get; set; } = SystemLanguage;

    /// <summary>The order Ctrl+Tab and Ctrl+Shift+Tab go through the tabs in.</summary>
    public CtrlTabOrder CtrlTabOrder { get; set; } = CtrlTabOrder.MostRecentlyUsed;

    /// <summary>What the file holds in this section that this version doesn't know, written back as it was.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}
