using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Chaos.NaCl;
using Oire.Stilion.Services;
using Oire.Stilion.Utils;
using Serilog;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// An appcast, its signature and the installer it offers, on an <see cref="UpdateServer"/>, signed with a key made
/// for the test and kept nowhere; and services that read them. The installer is bytes that aren't a program.
/// </summary>
internal sealed class SignedAppcast: IDisposable {
    public const string InstalledVersion = "1.0.0.33";
    public const string NewerVersion = "1.0.0.250";
    public const string AppcastPath = "/appcast.xml";
    public const string InstallerPath = "/stilion-setup.exe";

    private readonly byte[] seed = RandomNumberGenerator.GetBytes(32);
    private readonly List<UpdateService> services = [];
    private readonly string root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", "updates-" + Guid.NewGuid().ToString("N"));

    public SignedAppcast() {
        Folders = new AppFolders(root, root);
        PublicKey = Convert.ToBase64String(Ed25519.PublicKeyFromSeed(seed));
        (Logger, Log) = CollectingSink.CreateLogger();
    }

    public UpdateServer Server { get; } = new();

    public AppFolders Folders { get; }

    public FakeInstallerStarter Starter { get; } = new();

    /// <summary>What the services log.</summary>
    public CollectingSink Log { get; }

    /// <summary>The public half of the test's key.</summary>
    public string PublicKey { get; }

    /// <summary>The installer's bytes, several reads long.</summary>
    public byte[] Installer { get; } = Encoding.ASCII.GetBytes("Not a program. " + new string('x', 400_000));

    private ILogger Logger { get; }

    /// <summary>The folders of the installers downloaded so far.</summary>
    public IReadOnlyList<string> Downloads => Directory.GetDirectories(Folders.Updates);

    /// <summary>The signature of <paramref name="data"/> with the test's key.</summary>
    public string Sign(byte[] data) {
        Ed25519Signer signer = new();
        signer.InitWithNonExpandedPrivateKey(Ed25519.PublicKeyFromSeed(seed), seed);
        signer.AddToBuffer(data, 0, data.Length);
        return Convert.ToBase64String(signer.GenerateSignature());
    }

    /// <summary>Writes the test's key pair into <paramref name="folder"/>, in the files the release script reads.</summary>
    public void WriteKeyPair(string folder) {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "NetSparkle_Ed25519.priv"), Convert.ToBase64String(seed));
        File.WriteAllText(Path.Combine(folder, "NetSparkle_Ed25519.pub"), PublicKey);
    }

    /// <summary>Puts the installer on the server, and an appcast offering it as <paramref name="version"/>.</summary>
    /// <param name="version">The version offered.</param>
    /// <param name="address">Where the appcast says the installer is; where it is when null.</param>
    /// <param name="size">The size the appcast says it has, or "" for none; its own when null.</param>
    /// <param name="signature">The installer's signature; the right one when null.</param>
    /// <param name="notes">What else the item holds, such as its notes.</param>
    public void Publish(
        string version = NewerVersion,
        string? address = null,
        string? size = null,
        string? signature = null,
        string notes = ""
    ) {
        Server.Put(InstallerPath, Installer);
        PublishAppcast($"""
            <?xml version="1.0" encoding="utf-8"?>
            <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" xmlns:oire="{LocalizedAppCastGenerator.NotesNamespace}">
              <channel>
                <title>Stilion</title>
                <item>
                  <title>Stilion {version}</title>
                  {notes}
                  <enclosure url="{address ?? Server.AddressOf(InstallerPath).AbsoluteUri}" sparkle:version="{version}" length="{size ?? Installer.Length.ToString(CultureInfo.InvariantCulture)}" sparkle:os="windows" type="application/octet-stream" sparkle:signature="{signature ?? Sign(Installer)}" />
                </item>
              </channel>
            </rss>
            """);
    }

    /// <summary>Puts <paramref name="appcast"/> on the server, signed.</summary>
    public void PublishAppcast(string appcast) {
        var bytes = Encoding.UTF8.GetBytes(appcast);
        Server.Put(AppcastPath, bytes);
        PublishSignature(Sign(bytes));
    }

    /// <summary>Puts <paramref name="signature"/> on the server as the appcast's.</summary>
    public void PublishSignature(string signature) =>
        Server.Put(AppcastPath + UpdateService.SignatureSuffix, Encoding.ASCII.GetBytes(signature));

    /// <summary>A service that reads this appcast, allowed this server alone; disposed with this.</summary>
    /// <param name="publicKey">The key it checks with; the test's when null.</param>
    /// <param name="isAllowed">The addresses it may read; null for this server's.</param>
    /// <param name="installedVersion">The version it says it is.</param>
    /// <param name="language">The interface language.</param>
    /// <param name="silenceLimit">How long the server may stay silent; as in the app when null.</param>
    /// <param name="checkLimit">How long a whole check may take; as in the app when null.</param>
    public UpdateService CreateService(
        string? publicKey = null,
        Func<Uri, bool>? isAllowed = null,
        string installedVersion = InstalledVersion,
        string language = "en",
        TimeSpan? silenceLimit = null,
        TimeSpan? checkLimit = null
    ) {
        UpdateSource source = new() {
            AppcastAddress = Server.AddressOf(AppcastPath),
            PublicKey = publicKey ?? PublicKey,
            InstalledVersion = installedVersion,
            IsAllowed = isAllowed ?? (address => address.IsAbsoluteUri && address.Authority == Server.Authority),
        };
        UpdateService service = new(Folders, source, Starter, () => language, Logger, silenceLimit, checkLimit);
        services.Add(service);
        return service;
    }

    /// <summary>The update this offers, as a check would give it, with parts of it changed for the test.</summary>
    public UpdateInfo Offer(string version = NewerVersion, long? size = null, string? signature = null, string path = InstallerPath) => new() {
        Version = Version.Parse(version),
        Address = Server.AddressOf(path),
        Size = size ?? Installer.Length,
        Signature = signature ?? Sign(Installer),
    };

    /// <inheritdoc/>
    public void Dispose() {
        foreach (var service in services) {
            service.Dispose();
        }

        Server.Dispose();
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }
}
