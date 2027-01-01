namespace Oire.Stilion.Tools;

/// <summary>One tool of the <see cref="ToolManifest"/>, at the version Stilion was tested with.</summary>
internal sealed record Tool {
    /// <summary>What the code and the scripts call it, such as <c>ripgrep</c>; the name of its folder too.</summary>
    public required string Id { get; init; }

    /// <summary>The release, such as <c>16.0.0</c>.</summary>
    public required string Version { get; init; }

    /// <summary>Its archives, one for each platform.</summary>
    public required IReadOnlyList<ToolArchive> Archives { get; init; }
}
