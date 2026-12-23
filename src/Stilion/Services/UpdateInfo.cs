namespace Oire.Stilion.Services;

/// <summary>An update the appcast offers, as <see cref="UpdateService"/> read it once its signature was checked.</summary>
internal sealed record UpdateInfo {
    /// <summary>The new version, such as 1.0.0.250.</summary>
    public required Version Version { get; init; }

    /// <summary>What changed, in the interface language if it's there, as plain text; empty when there are no notes.</summary>
    public string ReleaseNotes { get; init; } = String.Empty;

    /// <summary>Where the installer is.</summary>
    public required Uri Address { get; init; }

    /// <summary>The installer's exact size in bytes: a download of any other is refused.</summary>
    public required long Size { get; init; }

    /// <summary>The installer's Ed25519 signature, in base64.</summary>
    public required string Signature { get; init; }
}
