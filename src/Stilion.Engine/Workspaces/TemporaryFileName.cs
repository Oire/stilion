using System.Buffers;
using System.Security.Cryptography;

namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// The names of the temporary files a <see cref="LocalWorkspace"/> writes through: <c>.stilion-</c>, 16
/// hexadecimal digits and <c>.tmp</c>. They are the app's own business: a listing and a watch leave them out.
/// </summary>
internal static class TemporaryFileName {
    private const string Prefix = ".stilion-";
    private const string Extension = ".tmp";

    /// <summary>How many random bytes name a temporary file, in hexadecimal.</summary>
    private const int RandomBytes = 8;

    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789abcdef");

    /// <summary>A new name, which no other write has.</summary>
    public static string Create() =>
        Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(RandomBytes)) + Extension;

    /// <summary>Whether the last part of <paramref name="path"/> is a name <see cref="Create"/> gives.</summary>
    public static bool IsAt(string path) {
        var name = Path.GetFileName(path.AsSpan());
        return name.Length == Prefix.Length + (2 * RandomBytes) + Extension.Length
            && name.StartsWith(Prefix, StringComparison.Ordinal)
            && name.EndsWith(Extension, StringComparison.Ordinal)
            && !name[Prefix.Length..^Extension.Length].ContainsAnyExcept(Digits);
    }
}
