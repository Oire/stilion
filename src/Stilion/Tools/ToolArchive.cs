namespace Oire.Stilion.Tools;

/// <summary>The archive a <see cref="Tool"/> comes in for one platform.</summary>
internal sealed record ToolArchive {
    /// <summary>The platform, a .NET runtime identifier, such as <c>win-x64</c>.</summary>
    public required string Platform { get; init; }

    /// <summary>Where it's downloaded from; its end says what it is, <c>.zip</c> or <c>.tar.gz</c>.</summary>
    public required Uri Url { get; init; }

    /// <summary>How many bytes it has.</summary>
    public required long Size { get; init; }

    /// <summary>Its SHA-256, in hexadecimal: nothing of an archive with another is ever used.</summary>
    public required string Sha256 { get; init; }
}
