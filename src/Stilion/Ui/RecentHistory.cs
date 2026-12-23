using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// The folders and files opened lately, which File, Open Recent lists: each list a WxKit
/// <see cref="FileHistory"/>, the most recent first, at most <see cref="MaxCount"/> long, a path
/// opened again going back to the top. Both are kept in the settings' <c>recent</c> section
/// (<see cref="FileHistory.Files"/>), so every window, and the next start, has them.
/// </summary>
/// <remarks>
/// Each window has its own, and takes the lists again when another window changes them
/// (<see cref="SettingsService.Changed"/>). The histories put no items on menus: Open Recent's menu
/// is built from them each time it opens (<see cref="RecentMenu"/>). Every member must be called on
/// the GUI thread.
/// </remarks>
internal sealed class RecentHistory: IDisposable {
    /// <summary>How many folders, and how many files, the lists keep.</summary>
    internal const int MaxCount = 9;

    private readonly SettingsService settings;
    private readonly FileHistory folders = new(MaxCount);
    private readonly FileHistory files = new(MaxCount);

    /// <summary>Takes the lists from <paramref name="settings"/>, and follows them as they change.</summary>
    public RecentHistory(SettingsService settings) {
        ArgumentNullException.ThrowIfNull(settings);

        this.settings = settings;
        Read();
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>The folders opened lately, the most recent first.</summary>
    public IReadOnlyList<string> Folders => folders.Files;

    /// <summary>The files opened lately, the most recent first.</summary>
    public IReadOnlyList<string> Files => files.Files;

    /// <summary>Whether either list has anything.</summary>
    public bool IsEmpty => folders.Count == 0 && files.Count == 0;

    /// <summary>Puts <paramref name="folder"/>, a full path, first among the folders.</summary>
    public void AddFolder(string folder) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        folders.AddFileToHistory(folder);
        Write();
    }

    /// <summary>Puts <paramref name="file"/>, a full path, first among the files.</summary>
    public void AddFile(string file) {
        ArgumentException.ThrowIfNullOrEmpty(file);

        files.AddFileToHistory(file);
        Write();
    }

    /// <summary>Takes <paramref name="path"/> off both lists, as when it's no longer there.</summary>
    public void Remove(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var changed = RemoveFrom(folders, path) | RemoveFrom(files, path);
        if (changed) {
            Write();
        }
    }

    /// <summary>Stops following the settings, and releases the histories.</summary>
    public void Dispose() {
        settings.Changed -= OnSettingsChanged;
        folders.Dispose();
        files.Dispose();
    }

    private static bool RemoveFrom(FileHistory history, string path) {
        var list = history.Files;
        for (var i = 0; i < list.Count; i++) {
            if (String.Equals(list[i], path, StringComparison.OrdinalIgnoreCase)) {
                history.RemoveFileFromHistory(i);
                return true;
            }
        }

        return false;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e) {
        if (e.Section == SettingsSection.Recent) {
            Read();
        }
    }

    /// <summary>Takes the lists from the settings, unless they say that already.</summary>
    private void Read() {
        var recent = settings.Current.Recent;
        if (!folders.Files.SequenceEqual(recent.Folders, StringComparer.Ordinal)) {
            folders.Files = recent.Folders;
        }

        if (!files.Files.SequenceEqual(recent.Files, StringComparer.Ordinal)) {
            files.Files = recent.Files;
        }
    }

    /// <summary>Keeps the lists in the settings, which tells the other windows.</summary>
    private void Write() {
        var current = settings.Current;
        settings.Update(current with {
            Recent = current.Recent with { Folders = [.. folders.Files], Files = [.. files.Files] },
        });
    }
}
