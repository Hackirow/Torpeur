namespace SpaceOpera.Data;

using System.Text.Json;
using System.Text.Json.Serialization;
using SpaceOpera.Core.Economy;

/// <summary>Lecture des fiches d'édifices (data/buildings.json), rangées par identifiant.</summary>
public static class BuildingLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed record File(List<BuildingDef> Buildings);

    public static IReadOnlyDictionary<string, BuildingDef> Load(string path) => Parse(System.IO.File.ReadAllText(path));

    public static IReadOnlyDictionary<string, BuildingDef> Parse(string json)
    {
        var file = JsonSerializer.Deserialize<File>(json, Options) ?? throw new CatalogException(["buildings.json vide"]);
        var errors = new List<string>();
        var defs = new SortedDictionary<string, BuildingDef>(StringComparer.Ordinal);
        foreach (var def in file.Buildings)
        {
            if (!defs.TryAdd(def.Id, def)) errors.Add($"édifice en double : {def.Id}");
            if (def.Climate != ClimateSource.None && !def.GivesEnergy) errors.Add($"{def.Id} : seul un édifice qui donne de l'énergie suit le soleil ou le vent (n° 1914)");
            if (def.Outputs.Count == 0 && def.Freight <= 0 && def.CrewPlaces <= 0) errors.Add($"{def.Id} : ni produit, ni fret, ni place d'école");
            foreach (var (resource, quantity) in def.Inputs.Concat(def.Outputs))
                if (quantity <= 0) errors.Add($"{def.Id} : quantité nulle ou négative pour {resource}");
        }
        if (errors.Count > 0) throw new CatalogException(errors);
        return defs;
    }
}
