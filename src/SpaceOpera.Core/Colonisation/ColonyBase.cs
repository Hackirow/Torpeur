namespace SpaceOpera.Core.Colonisation;

using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.State;

/// <summary>
/// Installation posée par un vaisseau colonial (n° 1942, 1943) : une planète habitée qui porte la base coloniale et
/// les petits édifices du chargement. La base produit son énergie et ses services, et son quai l'ouvre au marché ;
/// sa Gestion, son stockage et son logement ne sont pas encore comptés, comme pour les autres planètes.
/// </summary>
public static class ColonyBase
{
    public const string Kind = "colony.base";
    /// <summary>Équipes de la base (n° 1942).</summary>
    public const int Teams = 10;
    /// <summary>Équipes d'un petit édifice adapté : à la mesure de la base, 10 équipes pour 20 Soutes, arrondi en bas (Retenu CODE).</summary>
    public const int SmallBuildingTeams = Teams * ColonyCargo.HoldsPerBuilding / ColonyCargo.BaseHolds;
    /// <summary>Shifts de repas que les réserves doivent couvrir pour qu'une colonie soit viable (n° 1954, Retenu CODE).</summary>
    public const int ReserveShifts = 2;

    /// <summary>Pose la base et le chargement. Un site abandonné est réoccupé : sa planète reste la même.</summary>
    public static Planet Land(World world, StarSystem site, ColonyCargo cargo, GenerationRules? rules)
    {
        string id = PlanetId(site.Id);
        var planet = world.Planets.FirstOrDefault(p => p.Id == id);
        var body = BestBody(site, rules);
        if (planet is null) world.Planets.Add(planet = new Planet { Id = id, Name = site.Name + " colonie", System = site.Id, Body = body?.Id });

        planet.Inhabitants = cargo.Colonists;
        foreach (var (resource, quantity) in cargo.Reserves) planet.Add(resource, quantity);
        planet.Buildings.Add(new Building { Id = id + "-base", Kind = Kind, Teams = Teams });
        for (int i = 0; i < cargo.Buildings.Count; i++)
            planet.Buildings.Add(new Building
            {
                Id = $"{id}-{i + 1}", Kind = cargo.Buildings[i], Teams = SmallBuildingTeams,
                Fertility = body is null ? null : BestFertility(site, body, rules!),
            });
        return planet;
    }

    /// <summary>
    /// Viable (n° 1954) : la base est posée, toute l'énergie demandée est servie, et les repas en stock couvrent deux
    /// shifts.
    /// </summary>
    public static bool IsViable(World world, string system) =>
        world.Planets.FirstOrDefault(p => p.Id == PlanetId(system)) is { Inhabitants: > 0 } planet
        && planet.Buildings.FirstOrDefault(b => b.Kind == Kind) is { LastSupply: 100 }
        && planet.Stock(MarketSystem.Meal) >= planet.Inhabitants * ReserveShifts;

    /// <summary>
    /// Vide une colonie abandonnée. La planète reste dans la liste, déserte : son rang sert au journal et ne doit pas
    /// changer.
    /// </summary>
    public static void Abandon(World world, string system)
    {
        if (world.Planets.FirstOrDefault(p => p.Id == PlanetId(system)) is not { } planet) return;
        planet.Inhabitants = 0;
        planet.Buildings.Clear();
        planet.Stocks.Clear();
        planet.Prices.Clear();
        // Les flux du shift en cours partent aussi : sans cela, le marché coterait une planète déserte.
        planet.Offer.Clear();
        planet.Demand.Clear();
        planet.Services = 0;
    }

    public static string PlanetId(string system) => system + "-colony";

    /// <summary>Le corps solide de meilleure qualité, le plus proche de l'étoile à égalité ; null si le système n'est pas tiré.</summary>
    private static Body? BestBody(StarSystem site, GenerationRules? rules) =>
        rules is null || site.Star is not { } star ? null
            : site.Bodies.Where(b => b.Biomes.Count > 0).OrderByDescending(b => BodyValues.Quality(b, rules.Star(star), rules)).FirstOrDefault();

    private static int BestFertility(StarSystem site, Body body, GenerationRules rules) =>
        body.Biomes.Where(b => b.Share > 0).Max(b => BodyValues.Fertility(body, rules.Star(site.Star!.Value), b.Biome, rules));
}
