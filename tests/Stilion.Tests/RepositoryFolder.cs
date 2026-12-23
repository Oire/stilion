namespace Oire.Stilion.Tests;

/// <summary>The repository the tests run from, for the files that tests read as they are in it.</summary>
internal static class RepositoryFolder {
    private static readonly string Root = Find();

    /// <summary>The full path of a file or a folder in the repository.</summary>
    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string Find() {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent) {
            if (File.Exists(Path.Combine(folder.FullName, "Stilion.slnx"))) {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("The tests don't run from inside the repository.");
    }
}
