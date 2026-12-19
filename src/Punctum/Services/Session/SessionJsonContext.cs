using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oire.Punctum.Services.Session;

/// <summary>
/// The source-generated serializer for <c>session.json</c> (Native AOT allows no reflection): camelCase
/// names, indented, enums written as their names (<c>"lineEnding": "CrLf"</c>).
/// </summary>
/// <remarks>
/// Use <see cref="Readable"/>, not <c>Default</c>: it writes paths and names with letters outside ASCII
/// as they are. The file never goes into a web page, so the stricter escaping buys nothing.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true
)]
[JsonSerializable(typeof(SessionState))]
internal sealed partial class SessionJsonContext: JsonSerializerContext {
    /// <summary>The generated options with an encoder that escapes only what JSON requires.</summary>
    /// <remarks>
    /// Made on first use rather than in a static initializer: <c>Default</c> is initialized in the
    /// generated part of this class, and the order of static initializers across the parts of a class
    /// isn't defined.
    /// </remarks>
    public static SessionJsonContext Readable {
        get => field ??= new SessionJsonContext(
            new JsonSerializerOptions(Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }
        );
    }
}
