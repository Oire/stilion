using Oire.Stilion.Services;

namespace Oire.Stilion.Tests.Services;

/// <summary>An <see cref="IInstallerStarter"/> that starts nothing: no test ever starts an installer.</summary>
internal sealed class FakeInstallerStarter: IInstallerStarter {
    /// <summary>The installers it was asked to start.</summary>
    public List<string> Started { get; } = [];

    /// <summary>Whether starting works; false as when the user refuses Windows' question.</summary>
    public bool Works { get; set; } = true;

    /// <summary>The log the last one was told to write; null for none.</summary>
    public string? LogPath { get; private set; }

    /// <summary>What runs as it's asked, with the installer's path.</summary>
    public Action<string>? Starting { get; set; }

    /// <inheritdoc/>
    public bool NeedsAdministrator { get; set; }

    /// <inheritdoc/>
    public Task<bool> StartAsync(string path, string? logPath) {
        LogPath = logPath;
        Started.Add(path);
        Starting?.Invoke(path);
        return Task.FromResult(Works);
    }
}
