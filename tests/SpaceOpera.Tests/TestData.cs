namespace SpaceOpera.Tests;

using SpaceOpera.Core.Economy;
using SpaceOpera.Data;

internal static class TestData
{
    private static readonly Lazy<Catalog> _catalog = new(() =>
        CatalogLoader.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "data")));

    private static readonly Lazy<IReadOnlyDictionary<string, BuildingDef>> _buildings = new(() =>
        BuildingLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "buildings.json")));

    public static IReadOnlyDictionary<string, BuildingDef> Buildings => _buildings.Value;

    public static MarketRules Market { get; } =
        MarketRulesLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "market.json"));

    public static Catalog Catalog => _catalog.Value;
}
