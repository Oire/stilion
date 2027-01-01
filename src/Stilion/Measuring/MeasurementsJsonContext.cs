using System.Text.Json.Serialization;

namespace Oire.Stilion.Measuring;

/// <summary>
/// Serializes <see cref="ColoringMeasurements"/> and <see cref="SearchMeasurements"/> with code generated at build
/// time: JSON through reflection fails a Native AOT build, and is slower anyway.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true
)]
[JsonSerializable(typeof(ColoringMeasurements))]
[JsonSerializable(typeof(SearchMeasurements))]
internal sealed partial class MeasurementsJsonContext: JsonSerializerContext;
