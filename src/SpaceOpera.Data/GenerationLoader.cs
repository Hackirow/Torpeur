namespace SpaceOpera.Data;

using System.Text.Json;
using System.Text.Json.Serialization;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.State;

/// <summary>Lecture des règles de génération des systèmes (data/generation.json), avec leurs contrôles.</summary>
public static class GenerationLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static GenerationRules Load(string path) => Parse(File.ReadAllText(path));

    public static GenerationRules Parse(string json)
    {
        var rules = JsonSerializer.Deserialize<GenerationRules>(json, Options) ?? throw new CatalogException(["generation.json vide"]);
        var errors = new List<string>();
        if (rules.Elements < 1) errors.Add("elements : au moins un élément par système");
        if (rules.Stars is not { Count: > 0 }) errors.Add("stars : aucune étoile");
        else
        {
            if (rules.Stars.Sum(s => s.Frequency) != 100) errors.Add("stars : les fréquences ne font pas 100");
            foreach (var twice in rules.Stars.GroupBy(s => s.Kind).Where(g => g.Count() > 1)) errors.Add($"étoile en double : {twice.Key}");
            if (rules.Capital is null || rules.Stars.All(s => s.Kind != rules.Capital.Star)) errors.Add("capital : étoile sans fiche");
        }
        if (rules.Weights is null || rules.Weights.Planet <= 0) errors.Add("weights : le poids de la planète est obligatoire");
        if (rules.PlanetSizeMin > rules.PlanetSizeMax || rules.RichnessMin > rules.RichnessMax) errors.Add("une borne basse dépasse sa borne haute");
        if (rules.MoonSizes is not { Count: > 0 }) errors.Add("moonSizes : aucune taille de lune");
        if (rules.Atmosphere is null) errors.Add("atmosphere : seuils absents");
        foreach (var zone in new[] { OrbitZone.Hot, OrbitZone.Temperate })
            if ((rules.Types ?? []).Where(t => t.Zone == zone).Sum(t => t.Share) != 100)
                errors.Add($"types : les parts de la zone {zone} ne font pas 100");
        if (rules.Capital is { } start && (start.Rank < 1 || start.Rank > rules.Elements - rules.MaxMoons))
            errors.Add("capital : le rang imposé doit exister dans tout système");
        // Biomes et archétypes (n° 1707, 1847) : chaque archétype fait 100 et ne cite que des biomes connus.
        var biomes = (rules.Biomes ?? []).Select(b => b.Biome).ToHashSet();
        if (biomes.Count != Enum.GetValues<Biome>().Length) errors.Add("biomes : il faut une fiche par biome, sans doublon");
        foreach (var archetype in rules.Archetypes ?? [])
        {
            if (archetype.Shares.Sum(b => b.Share) != 100) errors.Add($"archétype {archetype.Type} : les parts ne font pas 100");
            if (archetype.Shares.Any(b => b.Share <= 0)) errors.Add($"archétype {archetype.Type} : part nulle ou négative");
        }
        foreach (var type in Enum.GetValues<BodyType>().Where(t => t != BodyType.GasGiant))
            if ((rules.Archetypes ?? []).Count(a => a.Type == type) != 1) errors.Add($"archétype manquant ou en double : {type}");
        if (rules.Weighting is null || rules.Weighting.Swing is < 0 or >= 100) errors.Add("weighting : variation hors de 0 à 99");
        if (rules.Districts is null || rules.Districts.GravityDivisor <= 0) errors.Add("districts : corrections absentes");
        if (rules.Climate is null) errors.Add("climate : indices absents");
        if (errors.Count > 0) throw new CatalogException(errors);
        return rules;
    }
}
