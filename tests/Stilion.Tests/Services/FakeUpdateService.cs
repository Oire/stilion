using Oire.Stilion.Services;

namespace Oire.Stilion.Tests.Services;

/// <summary>An <see cref="IUpdateService"/> that asks no server, downloads nothing and starts nothing.</summary>
internal sealed class FakeUpdateService: IUpdateService {
    /// <summary>What a check gives.</summary>
    public UpdateCheckResult Result { get; set; } = UpdateCheckResult.UpToDate;

    /// <summary>What a check waits for before it gives <see cref="Result"/>; null for nothing.</summary>
    public Task? CheckBlocker { get; set; }

    /// <summary>How many checks there were.</summary>
    public int Checks { get; private set; }

    /// <summary>What a download does; it fails when null.</summary>
    public Func<IProgress<int>, CancellationToken, Task<DownloadedUpdate?>>? Download { get; set; }

    /// <summary>Whether starting an installer works, asked as it would start; it doesn't when null.</summary>
    public Func<DownloadedUpdate, bool>? Install { get; set; }

    /// <summary>How the last update ended, taken once; null for none.</summary>
    public UpdateAttempt? LastAttempt { get; set; }

    /// <summary>How many times the earlier installers were deleted.</summary>
    public int Cleanings { get; private set; }

    /// <inheritdoc/>
    public bool CanCheck { get; set; } = true;

    /// <inheritdoc/>
    public bool NeedsAdministrator { get; set; }

    /// <summary>An update to 1.0.0.250, its notes <paramref name="notes"/>.</summary>
    public static UpdateInfo UpdateTo(string version = "1.0.0.250", string notes = "New\n\n• Faster starts") => new() {
        Version = Version.Parse(version),
        ReleaseNotes = notes,
        Address = new Uri("https://stilion.invalid/setup.exe"),
        Size = 4,
        Signature = "c2ln",
    };

    /// <summary>A file in the run's folders that stands for a downloaded installer, and isn't a program.</summary>
    public static DownloadedUpdate MakeDownloaded(UpdateInfo update) {
        var folder = Directory.CreateDirectory(Path.Combine(TestFolders.ForRun().Updates, Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(folder, "setup.txt");
        File.WriteAllText(path, "none");
        return new DownloadedUpdate(update, path);
    }

    /// <inheritdoc/>
    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default) {
        Checks++;
        if (CheckBlocker is not null) {
            await CheckBlocker.WaitAsync(cancellationToken);
        }

        return Result;
    }

    /// <inheritdoc/>
    public Task<DownloadedUpdate?> DownloadAsync(UpdateInfo update, IProgress<int> progress, CancellationToken cancellationToken) =>
        Download?.Invoke(progress, cancellationToken) ?? Task.FromResult<DownloadedUpdate?>(null);

    /// <inheritdoc/>
    public Task<bool> InstallAsync(DownloadedUpdate downloaded) {
        var isStarted = Install?.Invoke(downloaded) == true;
        downloaded.Dispose();
        return Task.FromResult(isStarted);
    }

    /// <inheritdoc/>
    public UpdateAttempt? TakeLastAttempt() {
        var attempt = LastAttempt;
        LastAttempt = null;
        return attempt;
    }

    /// <inheritdoc/>
    public void DeleteOldDownloads() => Cleanings++;
}
