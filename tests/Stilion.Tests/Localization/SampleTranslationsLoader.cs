using System.Text;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// Gives wxWidgets a catalog a test wrote, for one language, as if it were embedded in <c>stilion.exe</c>:
/// compiled as msgfmt compiles it, without its fuzzy and empty entries.
/// </summary>
internal sealed class SampleTranslationsLoader(string language, PoCatalog catalog): TranslationsLoader {
    public override byte[]? LoadCatalog(string domain, string code) =>
        domain == App.Name && code == language ? Compile() : null;

    public override IReadOnlyList<string> GetAvailableTranslations(string domain) => domain == App.Name ? [language] : [];

    /// <summary>
    /// The .mo file: a header of seven numbers, the length and the offset of each original, then of each
    /// translation, then the strings, each ending in a NUL, the originals in the order of their bytes.
    /// </summary>
    private byte[] Compile() {
        List<(byte[] Original, byte[] Translation)> strings = [
            .. catalog.Entries.Prepend(catalog.Header!)
                .Where(static entry => entry is { IsFuzzy: false, IsTranslated: true })
                .Select(static entry => (
                    Encoding.UTF8.GetBytes(entry.Plural is null ? entry.Key : $"{entry.Key}\0{entry.Plural}"),
                    Encoding.UTF8.GetBytes(String.Join('\0', entry.Translations))
                )),
        ];
        strings.Sort(static (first, second) => first.Original.AsSpan().SequenceCompareTo(second.Original));

        const int HeaderSize = 7 * sizeof(int);
        const uint Magic = 0x950412de;
        var tableSize = strings.Count * 2 * sizeof(int);
        using MemoryStream file = new();
        using BinaryWriter writer = new(file);
        writer.Write(Magic);
        foreach (var number in (int[])[0, strings.Count, HeaderSize, HeaderSize + tableSize, 0, HeaderSize + 2 * tableSize]) {
            writer.Write(number);
        }

        var texts = strings.Select(static pair => pair.Original).Concat(strings.Select(static pair => pair.Translation)).ToList();
        var offset = HeaderSize + 2 * tableSize;
        foreach (var text in texts) {
            writer.Write(text.Length);
            writer.Write(offset);
            offset += text.Length + 1;
        }

        foreach (var text in texts) {
            writer.Write(text);
            writer.Write((byte)0);
        }

        return file.ToArray();
    }
}
