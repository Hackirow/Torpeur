namespace SpaceOpera.Data;

using System.Text.Json;
using System.Text.Json.Serialization;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.State;

/// <summary>
/// Lecture et écriture d'une situation (data/situations/*.json). Une situation et une sauvegarde ont le même format
/// (n° 1789) : <see cref="Save"/> puis <see cref="Parse"/> rendent le même état de partie. Toute situation lue est
/// validée ; une erreur arrête le chargement avec la liste complète des fautes.
/// </summary>
public static class SituationLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase), new HexConverter() },
    };

    public static World Load(string path) => Parse(File.ReadAllText(path));

    public static World Parse(string json)
    {
        var world = JsonSerializer.Deserialize<World>(json, Options)
            ?? throw new CatalogException(["situation vide"]);
        var errors = SituationValidator.Validate(world);
        if (errors.Count > 0) throw new CatalogException(errors);
        return world;
    }

    public static string Save(World world) => JsonSerializer.Serialize(world, Options);

    /// <summary>Un hexagone s'écrit [q, r], comme sur la planche ART.</summary>
    private sealed class HexConverter : JsonConverter<Hex>
    {
        public override Hex Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var values = JsonSerializer.Deserialize<int[]>(ref reader);
            if (values is not { Length: 2 }) throw new JsonException("un hexagone s'écrit [q, r]");
            return new Hex(values[0], values[1]);
        }

        public override void Write(Utf8JsonWriter writer, Hex value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(value.Q);
            writer.WriteNumberValue(value.R);
            writer.WriteEndArray();
        }
    }
}
