using System.Globalization;
using Oire.Stilion.Coloring;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Measuring;

/// <summary>
/// A project of source files to search, the same each time: <see cref="SampleSources"/>' languages in turn, 50 to 350
/// lines a file, 25 files a folder, the folders nested, and a folder that <c>.gitignore</c> hides.
/// </summary>
internal static class SampleProject {
    /// <summary>
    /// A word in one of the files a search looks into, near the middle of the project, and in every hidden one.
    /// </summary>
    public const string RareWord = "quokka";

    /// <summary>The folder <c>.gitignore</c> hides.</summary>
    public const string HiddenFolder = "generated";

    private const int FilesPerFolder = 25;
    private const int FoldersPerArea = 20;
    private const int ShortestFile = 50;
    private const int LineCountRange = 301;

    /// <summary>
    /// Makes the project in <paramref name="folder"/>, which is made too, and must not hold anything yet.
    /// </summary>
    /// <param name="folder">The project's folder.</param>
    /// <param name="fileCount">
    /// How many source files a search looks into. The hidden folder has a tenth as many of its own, at least one, and
    /// <c>.gitignore</c> itself is a file of the project too.
    /// </param>
    public static void Create(string folder, int fileCount) {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentOutOfRangeException.ThrowIfLessThan(fileCount, 1);
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) {
            throw new ArgumentException("The folder isn't empty.", nameof(folder));
        }

        // ripgrep follows .gitignore only inside a Git repository, and takes a folder with .git in it for one.
        Directory.CreateDirectory(Path.Combine(folder, ".git"));
        File.WriteAllText(Path.Combine(folder, ".gitignore"), $"/{HiddenFolder}/\n");

        for (var index = 0; index < fileCount; index++) {
            WriteFile(Path.Combine(folder, "src"), index, hasRareWord: index == fileCount / 2);
        }

        for (var index = 0; index < Math.Max(1, fileCount / 10); index++) {
            WriteFile(Path.Combine(folder, HiddenFolder), index, hasRareWord: true);
        }
    }

    private static void WriteFile(string root, int index, bool hasRareWord) {
        var language = SampleSources.Languages[index % SampleSources.Languages.Count];
        var module = index / FilesPerFolder;
        var folder = Path.Combine(root, Numbered("area", module / FoldersPerArea), Numbered("module", module % FoldersPerArea));
        if (module % 2 == 1) {
            folder = Path.Combine(folder, "details");
        }

        // 37 and the range have no common factor, so the lengths of files side by side differ, whatever their language.
        var text = SampleSources.Build(language, ShortestFile + (index * 37 % LineCountRange));
        if (hasRareWord) {
            text += $"{ControlText.LineBreak}// {RareWord}{ControlText.LineBreak}";
        }

        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, Numbered("file", index) + SampleSources.GetExtension(language)), text);
    }

    private static string Numbered(string name, int number) =>
        name + number.ToString("00000", CultureInfo.InvariantCulture);
}
