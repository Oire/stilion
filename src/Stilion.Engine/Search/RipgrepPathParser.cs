using System.Buffers;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text;

namespace Oire.Stilion.Engine.Search;

/// <summary>Reads what <c>rg --files --null</c> writes: paths, each with a null character after it.</summary>
internal static class RipgrepPathParser {
    /// <summary>What the paths begin with when <c>.</c> is searched.</summary>
    private static readonly string CurrentFolder = "." + Path.DirectorySeparatorChar;

    /// <summary>
    /// Reads the paths as ripgrep writes them, <see cref="FromRoot"/>. A path cut short, as when ripgrep is stopped, is
    /// left out.
    /// </summary>
    /// <param name="output">ripgrep's standard output, which stays open.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static async IAsyncEnumerable<string> ParseAsync(
        Stream output,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(output);

        var reader = PipeReader.Create(output, new StreamPipeReaderOptions(leaveOpen: true));
        try {
            while (true) {
                var result = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                var rest = result.Buffer;
                while (rest.PositionOf((byte)0) is { } end) {
                    // A name that isn't valid UTF-8, which Linux allows, as in a search's results.
                    yield return FromRoot(Encoding.UTF8.GetString(rest.Slice(0, end)));
                    rest = rest.Slice(rest.GetPosition(1, end));
                }

                reader.AdvanceTo(rest.Start, rest.End);
                if (result.IsCompleted) {
                    yield break;
                }
            }
        } finally {
            await reader.CompleteAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A path ripgrep wrote, without the <c>./</c>, <c>.\</c> on Windows, that it begins with when the current folder is
    /// searched.
    /// </summary>
    public static string FromRoot(string path) {
        ArgumentNullException.ThrowIfNull(path);

        return path.StartsWith(CurrentFolder, StringComparison.Ordinal) ? path[CurrentFolder.Length..] : path;
    }
}
