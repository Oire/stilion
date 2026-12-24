using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tools;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Tools;

/// <summary>
/// A tool that stands for ripgrep, its archive on an <see cref="UpdateServer"/>, and downloaders allowed that server
/// alone, whose folders are the test's own.
/// </summary>
internal sealed class ServedTool: IDisposable {
    public const string Id = "ripgrep";
    public const string Version = "16.0.0";

    /// <summary>What the archives hold in place of the program.</summary>
    public const string Program = "not a program";

    /// <summary>The files of the archive, in a folder named after the version as ripgrep's own are.</summary>
    private static readonly (string Name, string Content)[] Files = [
        ("ripgrep-16.0.0/rg.exe", Program),
        ("ripgrep-16.0.0/doc/guide.md", "how to use it"),
    ];

    private readonly string root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", "tools-" + Guid.NewGuid().ToString("N"));
    private readonly List<ToolDownloader> downloaders = [];
    private readonly Serilog.ILogger logger;

    public ServedTool() {
        Folders = new AppFolders(root, root);
        (logger, Log) = CollectingSink.CreateLogger();
    }

    public UpdateServer Server { get; } = new();

    public AppFolders Folders { get; }

    /// <summary>What the downloaders log.</summary>
    public CollectingSink Log { get; }

    /// <summary>The folder the tool goes to.</summary>
    public string Target => Folders.GetToolFolder(Id, Version);

    /// <summary>The program, once it's there.</summary>
    public string Executable => Path.Combine(Target, "rg.exe");

    /// <summary>The folder of all the tool's versions.</summary>
    public string Versions => Path.GetDirectoryName(Target)!;

    /// <summary>The names of everything in <see cref="Versions"/>.</summary>
    public IReadOnlyList<string> Left =>
        Directory.Exists(Versions) ? [.. Directory.GetFileSystemEntries(Versions).Select(static path => Path.GetFileName(path))] : [];

    /// <summary>A zip archive of <paramref name="files"/>; as ripgrep's when none is given.</summary>
    public static byte[] Zip(params (string Name, string Content)[] files) {
        using MemoryStream content = new();
        using (ZipArchive zip = new(content, ZipArchiveMode.Create)) {
            foreach (var (name, text) in files.Length == 0 ? Files : files) {
                using var file = zip.CreateEntry(name).Open();
                file.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return content.ToArray();
    }

    /// <summary>A gzipped tar archive of <paramref name="files"/>; as ripgrep's when none is given.</summary>
    public static byte[] TarGz(params (string Name, string Content)[] files) => TarGz([
        .. (files.Length == 0 ? Files : files).Select(static file => new PaxTarEntry(TarEntryType.RegularFile, file.Name) {
            DataStream = new MemoryStream(Encoding.UTF8.GetBytes(file.Content)),
        }),
    ]);

    /// <summary>A gzipped tar archive of <paramref name="entries"/>.</summary>
    public static byte[] TarGz(IReadOnlyList<TarEntry> entries) {
        using MemoryStream content = new();
        using (GZipStream compressed = new(content, CompressionMode.Compress))
        using (TarWriter tar = new(compressed)) {
            foreach (var entry in entries) {
                tar.WriteEntry(entry);
            }
        }

        return content.ToArray();
    }

    /// <summary>
    /// Puts <paramref name="archive"/> on the server, and gives a downloader whose list names it: with its own size and
    /// hash unless the test gives others.
    /// </summary>
    public ToolDownloader Serve(
        byte[] archive,
        string path = "/tool.zip",
        string? sha256 = null,
        long? size = null,
        Func<Uri, bool>? isAllowed = null
    ) {
        Server.Put(path, archive);
        return CreateDownloader(path, sha256 ?? Convert.ToHexStringLower(SHA256.HashData(archive)), size ?? archive.Length, isAllowed);
    }

    /// <summary>A downloader whose list names what the server has at <paramref name="path"/>, or another one's address.</summary>
    public ToolDownloader CreateDownloader(string path, string sha256, long size, Func<Uri, bool>? isAllowed = null, TimeSpan? silenceLimit = null) {
        ToolManifest manifest = new() {
            Tools = [
                new Tool {
                    Id = Id,
                    Version = Version,
                    Archives = [
                        new ToolArchive { Platform = "linux-x64", Url = Server.AddressOf("/other"), Size = 1, Sha256 = "" },
                        new ToolArchive { Platform = "win-x64", Url = new Uri(Server.AddressOf("/"), path), Size = size, Sha256 = sha256 },
                    ],
                },
            ],
        };
        ToolDownloader downloader = new(
            Folders,
            manifest,
            isAllowed ?? (address => address.Authority == Server.Authority),
            logger,
            silenceLimit ?? TimeSpan.FromSeconds(5)
        );
        downloaders.Add(downloader);
        return downloader;
    }

    public void Dispose() {
        downloaders.ForEach(static downloader => downloader.Dispose());
        Server.Dispose();
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }
}
