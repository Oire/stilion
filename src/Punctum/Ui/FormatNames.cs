using System.Text;
using Oire.Punctum.Engine.Text;
using static WxKit.Gettext;
using CodePage = Oire.Punctum.Engine.Utils.Constants.CodePage;

namespace Oire.Punctum.Ui;

/// <summary>
/// The names the status bar shows for a file's encoding and line endings, as VS Code and Notepad++
/// show them: "UTF-8", "UTF-8 with BOM", "UTF-16 LE", "Windows-1252"; "LF", "CRLF", "CR".
/// </summary>
internal static class FormatNames {
    private const string WindowsPrefix = "windows-";

    // The legacy code pages' encodings, which the Engine registers only once it decodes a file.
    // Registering the same provider again does nothing.
    static FormatNames() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>The name of the encoding <paramref name="format"/> stores text in.</summary>
    public static string OfEncoding(TextFileFormat format) {
        ArgumentNullException.ThrowIfNull(format);

        return format.CodePage switch {
            CodePage.Utf8 => format.HasByteOrderMark ? _("UTF-8 with BOM") : "UTF-8",
            CodePage.Utf16LittleEndian => "UTF-16 LE",
            CodePage.Utf16BigEndian => "UTF-16 BE",
            _ => OfCodePage(format.CodePage),
        };
    }

    /// <summary>The name of <paramref name="lineEnding"/>.</summary>
    public static string OfLineEnding(LineEnding lineEnding) => lineEnding switch {
        LineEnding.Lf => "LF",
        LineEnding.CrLf => "CRLF",
        LineEnding.Cr => "CR",
        _ => throw new ArgumentOutOfRangeException(nameof(lineEnding), lineEnding, null),
    };

    /// <summary>
    /// A legacy code page's name: its web name, such as <c>windows-1251</c> or <c>iso-8859-2</c>, as
    /// "Windows-1251" and "ISO-8859-2"; "Code page N" when .NET doesn't know it.
    /// </summary>
    private static string OfCodePage(int codePage) {
        string name;
        try {
            name = Encoding.GetEncoding(codePage).WebName;
        } catch (Exception error) when (error is NotSupportedException or ArgumentException) {
            return _("Code page {0}", codePage);
        }

        return name.StartsWith(WindowsPrefix, StringComparison.OrdinalIgnoreCase)
            ? "Windows-" + name[WindowsPrefix.Length..]
            : name.ToUpperInvariant();
    }
}
