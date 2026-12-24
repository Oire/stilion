using System.Text.Json;
using AwesomeAssertions;

namespace Oire.Stilion.Tests.Measuring;

/// <summary>Checks the JSON the measurers write.</summary>
internal static class MeasurementsJson {
    /// <summary>Fails unless every value in <paramref name="json"/> is there.</summary>
    public static void ShouldBeFilled(string json) {
        using var document = JsonDocument.Parse(json);
        ShouldBeFilled(document.RootElement, "measurements");
    }

    /// <summary>
    /// Every value in <paramref name="element"/> is there: no null, no empty text or list, no
    /// negative number.
    /// </summary>
    private static void ShouldBeFilled(JsonElement element, string path) {
        switch (element.ValueKind) {
            case JsonValueKind.Object:
                element.EnumerateObject().Should().NotBeEmpty(path);
                foreach (var property in element.EnumerateObject()) {
                    ShouldBeFilled(property.Value, $"{path}.{property.Name}");
                }

                break;
            case JsonValueKind.Array:
                element.GetArrayLength().Should().BePositive(path);
                foreach (var item in element.EnumerateArray()) {
                    ShouldBeFilled(item, $"{path}[]");
                }

                break;
            case JsonValueKind.String:
                element.GetString().Should().NotBeNullOrWhiteSpace(path);
                break;
            case JsonValueKind.Number:
                element.GetDouble().Should().BeGreaterThanOrEqualTo(0, path);
                break;
            case JsonValueKind.True or JsonValueKind.False:
                break;
            default:
                throw new InvalidOperationException($"{path} is {element.ValueKind}.");
        }
    }
}
