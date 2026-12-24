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

/// <summary>Valeurs de départ d'un biome, sur 100 (n° 1707).</summary>
public sealed record BiomeDef(Biome Biome, int Habitability, int Fertility);

/// <summary>Archétype d'un type de corps : la part de chaque biome, en % (n° 1847).</summary>
public sealed record Archetype(BodyType Type, IReadOnlyList<BiomeShare> Shares);

/// <summary>
/// Pondération des biomes d'un corps (n° 1856) : chaque part varie au hasard de ± <paramref name="Swing"/> % de sa
/// valeur ; la montagne perd <paramref name="MountainPerGravityPoint"/> % de sa part par point de gravité au-dessus
/// de 50, et en gagne autant par point en dessous.
/// </summary>
public sealed record BiomeWeighting(int Swing, int MountainPerGravityPoint);

/// <summary>
/// Corrections des valeurs d'un district (n° 1848) : habitabilité selon la zone et l'atmosphère, moins l'écart de
/// gravité à 50 divisé par <paramref name="GravityDivisor"/>.
/// </summary>
public sealed record DistrictCorrections(int TemperateZone, int OtherZone, int NoAtmosphere, int GravityDivisor);

/// <summary>Soleil selon la zone, avant la correction de l'étoile, et poids d'un point d'écart à 50 dans MOD, en % (n° 1849).</summary>
public sealed record Climate(int SunHot, int SunTemperate, int SunCold, int ModPerPoint);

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
    CapitalStart Capital,
    IReadOnlyList<BiomeDef> Biomes,
    IReadOnlyList<Archetype> Archetypes,
    BiomeWeighting Weighting,
    DistrictCorrections Districts,
    Climate Climate)
{
    public StarDef Star(StarKind kind) => Stars.First(s => s.Kind == kind);

    public BiomeDef Biome(Biome biome) => Biomes.First(b => b.Biome == biome);

    /// <summary>Archétype d'un type, ou null pour un type sans district (géante gazeuse).</summary>
    public Archetype? ArchetypeOf(BodyType type) => Archetypes.FirstOrDefault(a => a.Type == type);
}
