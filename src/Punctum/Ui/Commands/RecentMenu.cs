using WxKit;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui.Commands;

/// <summary>
/// The menu File, Open Recent pops up: the folders opened lately, then, after a separator, the
/// files, each the most recent first (<see cref="RecentHistory"/>). Each item says the name, then
/// the folder it's in, such as "punctum in C:\repos"; the first nine have their number as their
/// mnemonic, the tenth 0, and the rest none.
/// </summary>
internal static class RecentMenu {
    /// <summary>
    /// The id of the first item, the next ones following: above every <see cref="CommandId"/> and
    /// the Window menu's documents, below the themes' items (<see cref="ThemeMenu.FirstThemeId"/>).
    /// </summary>
    internal const int FirstItemId = 29001;

    /// <summary>
    /// The menu for <paramref name="folders"/> and <paramref name="files"/>, each item calling
    /// <paramref name="open"/> with its path and whether it's a folder. Dispose of it once shown.
    /// </summary>
    public static Menu Build(IReadOnlyList<string> folders, IReadOnlyList<string> files, Action<string, bool> open) {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(open);

        Menu menu = new();
        var index = 0;
        foreach (var folder in folders) {
            Append(menu, index++, folder, isFolder: true, open);
        }

        if (folders.Count > 0 && files.Count > 0) {
            menu.AppendSeparator();
        }

        foreach (var file in files) {
            Append(menu, index++, file, isFolder: false, open);
        }

        return menu;
    }

    /// <summary>
    /// The text of the item at <paramref name="index"/>, from 0, for <paramref name="path"/>: its
    /// number as its mnemonic for the first ten, then its name and the folder it's in.
    /// </summary>
    internal static string ItemText(int index, string path) {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentException.ThrowIfNullOrEmpty(path);

        var trimmed = Path.TrimEndingDirectorySeparator(path);
        var name = Path.GetFileName(trimmed);
        var folder = Path.GetDirectoryName(trimmed);
        var described = name.Length == 0 || folder is null ? trimmed : _("{0} in {1}", name, folder);
        // An ampersand in a path stands for itself.
        var shown = described.Replace("&", "&&", StringComparison.Ordinal);
        return index switch {
            < 9 => $"&{index + 1} {shown}",
            9 => $"1&0 {shown}",
            _ => shown,
        };
    }

    private static void Append(Menu menu, int index, string path, bool isFolder, Action<string, bool> open) =>
        menu.Append(FirstItemId + index, ItemText(index, path)).Click += (_, _) => open(path, isFolder);
}
