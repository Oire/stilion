using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The folders and files opened lately: the most recent first, each once, nine at most, kept in the
/// settings for every window; and how File, Open Recent names them.
/// </summary>
public sealed class RecentHistoryTests: IDisposable {
    /// <summary>A folder of this test class's own, for the settings.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(RecentHistoryTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly SettingsService settings;

    public RecentHistoryTests() {
        settings = new SettingsService(new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local")));
        settings.Load();
    }

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public Task PutsWhatWasOpenedLastFirstAndEachOnce() => Gui.Run(() => {
        using RecentHistory history = new(settings);
        history.IsEmpty.Should().BeTrue();

        history.AddFolder(@"C:\one");
        history.AddFolder(@"C:\two");
        history.AddFolder(@"C:\one");
        history.AddFile(@"C:\one\a.txt");

        history.IsEmpty.Should().BeFalse();
        history.Folders.Should().Equal(@"C:\one", @"C:\two");
        history.Files.Should().Equal(@"C:\one\a.txt");
    });

    [Fact]
    public Task KeepsNineOfEach() => Gui.Run(() => {
        using RecentHistory history = new(settings);

        for (var i = 1; i <= RecentHistory.MaxCount + 2; i++) {
            history.AddFile($@"C:\file{i}.txt");
        }

        history.Files.Should().HaveCount(RecentHistory.MaxCount);
        history.Files[0].Should().Be(@"C:\file11.txt");
    });

    [Fact]
    public Task KeepsTheListsInTheSettingsWhichEveryWindowFollows() => Gui.Run(() => {
        using RecentHistory first = new(settings);
        using RecentHistory second = new(settings);

        first.AddFolder(@"C:\project");
        first.AddFile(@"C:\project\main.cs");

        settings.Current.Recent.Folders.Should().Equal(@"C:\project");
        settings.Current.Recent.Files.Should().Equal(@"C:\project\main.cs");
        second.Folders.Should().Equal(@"C:\project");
        second.Files.Should().Equal(@"C:\project\main.cs");

        settings.Load();
        using RecentHistory next = new(settings);
        next.Folders.Should().Equal([@"C:\project"], "the next start has them");
    });

    [Fact]
    public Task TakesAPathOffBothLists() => Gui.Run(() => {
        using RecentHistory history = new(settings);
        history.AddFolder(@"C:\gone");
        history.AddFolder(@"C:\kept");
        history.AddFile(@"C:\kept\a.txt");

        history.Remove(@"C:\GONE");

        history.Folders.Should().Equal(@"C:\kept");
        settings.Current.Recent.Folders.Should().Equal(@"C:\kept");
        history.Files.Should().Equal(@"C:\kept\a.txt");
    });

    [Theory]
    [InlineData(0, @"C:\projects\stilion", @"&1 stilion in C:\projects")]
    [InlineData(8, @"C:\notes.txt", @"&9 notes.txt in C:\")]
    [InlineData(9, @"C:\tom & jerry\a.txt", @"1&0 a.txt in C:\tom && jerry")]
    [InlineData(10, @"C:\b.txt", @"b.txt in C:\")]
    [InlineData(0, @"D:\", @"&1 D:\")]
    public void NamesEachItemOfOpenRecentAndNumbersTheFirstTen(int index, string path, string text) =>
        RecentMenu.ItemText(index, path).Should().Be(text);
}
