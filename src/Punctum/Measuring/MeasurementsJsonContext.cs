using System.Text.Json.Serialization;

namespace Oire.Punctum.Measuring;

/// <summary>
/// Serializes <see cref="ColoringMeasurements"/> with code generated at build time: JSON through
/// reflection fails a Native AOT build, and is slower anyway.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true
)]
[JsonSerializable(typeof(ColoringMeasurements))]
internal sealed partial class MeasurementsJsonContext: JsonSerializerContext;
