namespace SpaceOpera.Data;

using System.Text.Json;
using SpaceOpera.Core.Economy;

/// <summary>
/// Lecture des réserves du marché (data/market.json, n° 1967 et 1985). Une durée absente, nulle ou négative arrête le
/// chargement : le prix ne saurait pas quel stock viser.
/// </summary>
public static class MarketRulesLoader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private sealed record File(Dictionary<string, int>? DemandShifts, int DefaultDemandShifts, int ProductionShifts);

    public static MarketRules Load(string path) => Parse(System.IO.File.ReadAllText(path));

    public static MarketRules Parse(string json)
    {
        var file = JsonSerializer.Deserialize<File>(json, Options) ?? throw new CatalogException(["market.json vide"]);
        var demand = file.DemandShifts ?? [];
        var errors = new List<string>();
        foreach (var (resource, shifts) in demand.OrderBy(d => d.Key, StringComparer.Ordinal))
            if (shifts <= 0) errors.Add($"market.json : la réserve de {resource} doit durer au moins un shift");
        if (file.DefaultDemandShifts <= 0) errors.Add("market.json : defaultDemandShifts doit valoir au moins 1");
        if (file.ProductionShifts <= 0) errors.Add("market.json : productionShifts doit valoir au moins 1");
        if (errors.Count > 0) throw new CatalogException(errors);
        return new MarketRules(demand, file.DefaultDemandShifts, file.ProductionShifts);
    }
}
