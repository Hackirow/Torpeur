namespace SpaceOpera.Core.Generation;

using SpaceOpera.Core.State;

/// <summary>
/// Fiche d'une étoile (n° 1844) : sa fréquence sur 100, le nombre de rangs chauds (le rang suivant est tempéré, les
/// autres froids), et ses corrections aux indices sur 100. Une binaire a toujours un champ d'astéroïdes au premier rang.
/// </summary>
public sealed record StarDef(
    StarKind Kind, int Frequency, int HotRanks, int Sun, int Mineral, int Habitability, int Fertility,
    bool FirstRankAsteroids = false)
{
    public OrbitZone ZoneOf(int rank) =>
        rank <= HotRanks ? OrbitZone.Hot : rank == HotRanks + 1 ? OrbitZone.Temperate : OrbitZone.Cold;
}

/// <summary>Poids de tirage d'un élément (n° 1845). La géante ne se tire qu'en zone froide, la lune qu'après une planète ou une géante.</summary>
public sealed record ElementWeights(int Planet, int Asteroids, int GasGiant, int Moon);

/// <summary>Gravité minimale pour garder une atmosphère, selon la zone (n° 1846).</summary>
public sealed record AtmosphereThresholds(int Hot, int Temperate, int Cold)
{
    public int Of(OrbitZone zone) => zone switch { OrbitZone.Hot => Hot, OrbitZone.Temperate => Temperate, _ => Cold };
}

/// <summary>Part d'un type, sur 100, parmi les corps avec atmosphère d'une zone (n° 1847).</summary>
public sealed record TypeShare(OrbitZone Zone, BodyType Type, int Share);

/// <summary>Planète imposée au système d'une capitale (n° 1850).</summary>
public sealed record CapitalStart(StarKind Star, int Rank, int Size, int Richness, BodyType Type);

/// <summary>
/// Règles de génération d'un système (data/generation.json). Toutes les valeurs sont des valeurs de départ, à régler
/// par TST. Le nombre d'éléments est un paramètre : six est la base des tests (n° 1835).
/// </summary>
public sealed record GenerationRules(
    int Elements,
    int MaxMoons,
    IReadOnlyList<StarDef> Stars,
    ElementWeights Weights,
    int PlanetSizeMin,
    int PlanetSizeMax,
    IReadOnlyList<int> MoonSizes,
    int RichnessMin,
    int RichnessMax,
    AtmosphereThresholds Atmosphere,
    IReadOnlyList<TypeShare> Types,
    CapitalStart Capital)
{
    public StarDef Star(StarKind kind) => Stars.First(s => s.Kind == kind);
}
