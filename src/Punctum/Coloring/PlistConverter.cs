using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Turns a TextMate grammar written as an XML property list, a <c>.tmLanguage</c> or <c>.plist</c>
/// file, into the same grammar in JSON, which TextMateSharp reads: a <c>dict</c> becomes an object, an
/// <c>array</c> an array, a <c>string</c> a string, <c>integer</c> and <c>real</c> numbers, and
/// <c>true</c> and <c>false</c> booleans.
/// </summary>
/// <remarks>
/// TextMateSharp reads only JSON grammars until a release has danipen/TextMateSharp#154. The file is
/// untrusted: its document type is never read or fetched, so no entity it declares is expanded, and
/// nesting deeper than <see cref="MaxDepth"/> is refused.
/// </remarks>
internal static class PlistConverter {
    /// <summary>How deep values may nest; a grammar nests a few dozen levels at most.</summary>
    public const int MaxDepth = 256;

    private static readonly XmlReaderSettings ReaderSettings = new() {
        // A plist declares Apple's DTD: never read it, nor fetch anything.
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        // Only XML's own entities, such as &amp;, are left; 0 would mean no limit at all.
        MaxCharactersFromEntities = 1024,
    };

    private static readonly JsonWriterOptions WriterOptions = new() {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = MaxDepth + 1,
    };

    /// <summary>The property list in <paramref name="xml"/>, as UTF-8 JSON.</summary>
    /// <exception cref="InvalidDataException">It isn't XML, or not a property list.</exception>
    public static byte[] ToJson(string xml) {
        ArgumentNullException.ThrowIfNull(xml);

        using MemoryStream stream = new();
        try {
            using var reader = XmlReader.Create(new StringReader(xml), ReaderSettings);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "plist" || reader.IsEmptyElement) {
                throw new InvalidDataException("The XML isn't a property list.");
            }

            reader.Read();
            if (reader.MoveToContent() != XmlNodeType.Element) {
                throw new InvalidDataException("The property list holds no value.");
            }

            using Utf8JsonWriter writer = new(stream, WriterOptions);
            Write(reader, writer, 0);
        } catch (XmlException error) {
            throw new InvalidDataException("The text isn't XML.", error);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Writes the value whose element <paramref name="reader"/> is on, at <paramref name="depth"/>,
    /// and leaves the reader after the element.
    /// </summary>
    private static void Write(XmlReader reader, Utf8JsonWriter writer, int depth) {
        if (depth > MaxDepth) {
            throw new InvalidDataException("The property list nests too deep.");
        }

        switch (reader.LocalName) {
            case "dict":
                writer.WriteStartObject();
                ReadChildren(reader, () => {
                    if (reader.LocalName != "key") {
                        throw new InvalidDataException("A property list's dict holds a value with no key.");
                    }

                    var key = reader.ReadElementContentAsString();
                    if (reader.MoveToContent() != XmlNodeType.Element) {
                        throw new InvalidDataException("A property list's dict holds a key with no value.");
                    }

                    writer.WritePropertyName(key);
                    Write(reader, writer, depth + 1);
                });
                writer.WriteEndObject();
                break;
            case "array":
                writer.WriteStartArray();
                ReadChildren(reader, () => Write(reader, writer, depth + 1));
                writer.WriteEndArray();
                break;
            case "string" or "date" or "data":
                writer.WriteStringValue(reader.ReadElementContentAsString());
                break;
            case "integer":
                writer.WriteNumberValue(
                    Int64.TryParse(reader.ReadElementContentAsString().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)
                        ? integer
                        : throw new InvalidDataException("A property list's integer isn't a number.")
                );
                break;
            case "real":
                writer.WriteNumberValue(
                    Double.TryParse(reader.ReadElementContentAsString().Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var real)
                        && Double.IsFinite(real)
                        ? real
                        : throw new InvalidDataException("A property list's real isn't a number.")
                );
                break;
            case "true" or "false":
                var value = reader.LocalName == "true";
                reader.ReadElementContentAsString();
                writer.WriteBooleanValue(value);
                break;
            default:
                throw new InvalidDataException($"A property list holds {reader.LocalName}, which isn't a value.");
        }
    }

    /// <summary>
    /// Runs <paramref name="readChild"/> on each child element of the element <paramref name="reader"/>
    /// is on, each of which leaves the reader after its child, and leaves the reader after the element.
    /// </summary>
    private static void ReadChildren(XmlReader reader, Action readChild) {
        if (reader.IsEmptyElement) {
            reader.Read();
            return;
        }

        reader.Read();
        while (reader.MoveToContent() == XmlNodeType.Element) {
            readChild();
        }

        if (reader.NodeType != XmlNodeType.EndElement) {
            throw new InvalidDataException("A property list holds text outside its values.");
        }

        reader.Read();
    }
}
