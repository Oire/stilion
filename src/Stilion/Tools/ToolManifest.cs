using System.Text.Json;

namespace Oire.Stilion.Tools;

/// <summary>
/// The tools Stilion or its build downloads, each at one version: <c>tools.json</c>, which
/// <c>scripts/Tools.psm1</c> explains field by field, and which <c>stilion.exe</c> embeds.
/// </summary>
internal sealed record ToolManifest {
    /// <summary>The name <c>tools.json</c> is embedded under.</summary>
    private const string ResourceName = "tools.json";

    /// <summary>The list this Stilion was built with, read once.</summary>
    public static ToolManifest Embedded => field ??= ReadEmbedded();

    /// <summary>The tools, in no order that matters.</summary>
    public required IReadOnlyList<Tool> Tools { get; init; }

    /// <summary>The tool whose <see cref="Tool.Id"/> is <paramref name="id"/>.</summary>
    /// <exception cref="ArgumentException">The list has no such tool.</exception>
    public Tool GetTool(string id) =>
        Tools.FirstOrDefault(tool => String.Equals(tool.Id, id, StringComparison.Ordinal))
            ?? throw new ArgumentException($"tools.json has no tool named {id}.", nameof(id));

    private static ToolManifest ReadEmbedded() {
        using var content = typeof(ToolManifest).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} isn't embedded.");
        return JsonSerializer.Deserialize(content, ToolsJsonContext.Default.ToolManifest)
            ?? throw new InvalidOperationException($"{ResourceName} is empty.");
    }
}
