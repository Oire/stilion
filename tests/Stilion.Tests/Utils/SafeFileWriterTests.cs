using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Utils;

/// <summary>The app's own files, written or set aside while another program has the one before open for a moment.</summary>
public sealed class SafeFileWriterTests: IDisposable {
    private readonly string folder = Directory.CreateTempSubdirectory("stilion-writer-").FullName;
    private readonly string path;

    public SafeFileWriterTests() => path = Path.Combine(folder, "settings.json");

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>Opens <paramref name="file"/> as a scanner does, sharing all but deleting.</summary>
    private static FileStream Hold(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WaitsForAFileHeldForAMoment(bool isTarget) {
        var source = Path.Combine(folder, "new");
        File.WriteAllText(path, "old");
        File.WriteAllText(source, "new");
        using var holder = Hold(isTarget ? path : source);
        using System.Threading.Timer letGo = new(_ => holder.Dispose(), null, TimeSpan.FromMilliseconds(5), Timeout.InfiniteTimeSpan);

        SafeFileWriter.Replace(source, path);

        File.ReadAllText(path).Should().Be("new");
        File.Exists(source).Should().BeFalse();
    }

    [Fact]
    public void AFileThatStaysHeldKeepsWhatItHolds() {
        File.WriteAllText(path, "old");
        using (Hold(path)) {
            var write = () => SafeFileWriter.Write(path, Encoding.UTF8.GetBytes("new"));

            write.Should().Throw<UnauthorizedAccessException>();
        }

        File.ReadAllText(path).Should().Be("old");
        Directory.GetFiles(folder).Should().Equal([path], "the temporary file is removed");
    }
}
