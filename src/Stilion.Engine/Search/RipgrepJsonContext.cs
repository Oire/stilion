using System.Text.Json.Serialization;
using Oire.Stilion.Engine.Search.Ripgrep;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// The source-generated reader of ripgrep's JSON (Native AOT allows no reflection): snake_case names, and a value that
/// is missing or null where the records need one is an error rather than a null nobody expects.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true
)]
[JsonSerializable(typeof(RipgrepMessage))]
[JsonSerializable(typeof(RipgrepMatch))]
internal sealed partial class RipgrepJsonContext: JsonSerializerContext;
