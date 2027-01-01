using Oire.Stilion.Utils;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Services;

/// <summary>Where updates come from, and what makes one acceptable.</summary>
internal sealed record UpdateSource {
    /// <summary>Stilion's own.</summary>
    public static UpdateSource Stilion => new() {
        AppcastAddress = new Uri(App.AppcastUrl),
        PublicKey = App.UpdatePublicKey,
        InstalledVersion = AppVersion.Current,
    };

    /// <summary>The appcast; its signature is at the same address with <c>.signature</c> after it.</summary>
    public required Uri AppcastAddress { get; init; }

    /// <summary>The Ed25519 public key both the appcast and the installers are checked with, base64 of 32 bytes.</summary>
    public required string PublicKey { get; init; }

    /// <summary>This copy's version: only a newer one is taken.</summary>
    public required string InstalledVersion { get; init; }

    /// <summary>
    /// Whether an address may be read, asked before every request, redirections included: HTTPS alone. Tests
    /// allow their own server on this computer.
    /// </summary>
    public Func<Uri, bool> IsAllowed { get; init; } = IsHttps;

    /// <summary>Whether <paramref name="address"/> is an HTTPS one, the only kind Stilion reads anything from.</summary>
    public static bool IsHttps(Uri address) {
        ArgumentNullException.ThrowIfNull(address);

        return address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps;
    }
}
