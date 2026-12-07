using System.Text.Json;

namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// The single set of JSON options used to read every StatsBomb file.
/// </summary>
public static class StatsBombJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            // StatsBomb writes snake_case ("possession_team"); this maps it to PascalCase properties without attributes.
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            // Make the C# signatures the contract: a non-nullable property rejects null,
            // and a constructor parameter without a default value must be present in the JSON.
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
        };

        // Frozen so no caller can change how files are read after startup.
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
