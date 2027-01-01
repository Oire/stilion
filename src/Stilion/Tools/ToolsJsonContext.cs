using System.Text.Json.Serialization;

namespace Oire.Stilion.Tools;

/// <summary>
/// The source-generated reader of <c>tools.json</c> (Native AOT allows no reflection). What only the scripts need
/// there is passed over.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ToolManifest))]
internal sealed partial class ToolsJsonContext: JsonSerializerContext;
