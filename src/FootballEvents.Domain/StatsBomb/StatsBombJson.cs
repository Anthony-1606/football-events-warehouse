using System.Text.Encodings.Web;
using System.Text.Json;

namespace FootballEvents.Domain.StatsBomb;

/// <summary>
/// The JSON options used to read every StatsBomb file, and to write back the fields kept as raw JSON.
/// </summary>
public static class StatsBombJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>
    /// For <see cref="EventDto.Extra"/> going to core.Event.ExtraJson.
    /// </summary>
    public static JsonSerializerOptions WriteOptions { get; } = CreateWriteOptions();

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

    private static JsonSerializerOptions CreateWriteOptions()
    {
        var options = new JsonSerializerOptions
        {
            // Keep names readable ("Gnégnéri", not "Gn\u00e9gn\u00e9ri"). The default encoder escapes every
            // non-ASCII character to be safe inside HTML; this text goes to a database column, not to a web page.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
