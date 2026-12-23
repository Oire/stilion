using System.Text;

namespace Oire.Stilion.Engine.Tests.Text;

/// <summary>Encodings and encoded text for the text file tests.</summary>
internal static class TestEncodings {
    /// <summary>
    /// The encoding of a code page, the legacy ones included, without registering the code pages
    /// for the whole process: the tests mustn't depend on the Engine having done it.
    /// </summary>
    public static Encoding Get(int codePage) =>
        CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);

    /// <summary>The bytes of <paramref name="text"/> in a code page, its byte order mark first if asked.</summary>
    public static byte[] Bytes(string text, int codePage, bool hasByteOrderMark = false) {
        var encoding = Get(codePage);
        return [.. hasByteOrderMark ? encoding.Preamble : [], .. encoding.GetBytes(text)];
    }
}
