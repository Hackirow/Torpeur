namespace SpaceOpera.Core.Generation;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Core.State;

/// <summary>
/// Génération des systèmes stellaires (n° 1844 à 1847, 1850). Elle ne touche qu'aux systèmes sans étoile : un système
/// écrit à la main dans la situation reste tel quel (n° 183). Chaque système a son propre flux de tirages, dérivé de
/// la graine de la partie et de son rang : ajouter un système ne change pas les autres, et la même situation donne
/// toujours la même galaxie. Chaque tirage va au journal.
/// </summary>
public static class SystemGenerator
{
    public const string Phase = "Generation";

    /// <summary>Tire l'étoile et les éléments de tous les systèmes qui n'en ont pas. Rend le nombre de systèmes tirés.</summary>
    public static int Fill(World world, GenerationRules rules, BattleJournal? journal = null)
    {
        int filled = 0;
        var capitals = world.Nations.Select(n => n.Capital).ToHashSet(StringComparer.Ordinal);
        for (int i = 0; i < world.Systems.Count; i++)
        {
            var system = world.Systems[i];
            if (system.Star is not null) continue;
            Generate(system, i, capitals.Contains(system.Id), world.Seed, rules, journal);
            filled++;
        }
        return filled;
    }

    private static void Generate(StarSystem system, int index, bool capital, ulong seed, GenerationRules rules, BattleJournal? journal)
    {
        var rng = new RngStream(seed, DrawPurpose.Generation, 0, index);

        // L'étoile : imposée pour une capitale (n° 1850), sinon tirée selon les fréquences (n° 1844).
        var star = capital ? rules.Star(rules.Capital.Star) : DrawStar(rules, ref rng);
        system.Star = star.Kind;
        system.Bodies.Clear();
        var drawn = journal?.Add(0, Phase, "StarDrawn:" + star.Kind, index, -1, null, capital ? 1 : 0);

        // Les éléments, un par un, du plus proche au plus lointain (n° 1845).
        int rank = 0, moons = 0;
        Body? previous = null;
        for (int e = 0; e < rules.Elements; e++)
        {
            bool afterPlanet = previous is { Kind: BodyKind.Planet or BodyKind.GasGiant };
            var kind = DrawKind(rules, star, rank + 1, afterPlanet && moons < rules.MaxMoons, ref rng);
            // Premier rang d'une binaire : toujours un champ d'astéroïdes (n° 1844).
            if (rank == 0 && star.FirstRankAsteroids) kind = BodyKind.AsteroidField;

            Body body;
            if (kind == BodyKind.Moon)
            {
                // La lune partage l'orbite et la zone de son astre, et n'avance pas le rang.
                moons++;
                body = Solid($"{system.Id}-{rank}m", kind, rank, previous!.Zone, Pick(rules.MoonSizes, ref rng), star, rules, ref rng);
            }
            else
            {
                rank++;
                var zone = star.ZoneOf(rank);
                string id = $"{system.Id}-{rank}";
                if (capital && rank == rules.Capital.Rank)
                    body = Imposed(id, zone, rules);
                else if (kind == BodyKind.GasGiant)
                    body = new Body(id, kind, rank, zone, BodyType.GasGiant);
                else if (kind == BodyKind.AsteroidField)
                {
                    int richness = Richness(star, rules, ref rng);
                    body = new Body(id, kind, rank, zone, BodyType.AsteroidField)
                    {
                        Richness = richness, Biomes = Weighted(BodyType.AsteroidField, 0, rules, ref rng),
                    };
                }
                else
                    body = Solid(id, kind, rank, zone, Between(rules.PlanetSizeMin, rules.PlanetSizeMax, ref rng), star, rules, ref rng);
            }

            system.Bodies.Add(body);
            previous = body;
            journal?.Add(0, Phase, "BodyDrawn:" + body.Kind, index, body.Rank, drawn,
                (int)body.Zone, body.Size, body.Richness, body.Gravity, body.Atmosphere ? 1 : 0, (int)body.Type);
        }
    }

    private static StarDef DrawStar(GenerationRules rules, ref RngStream rng)
    {
        int roll = rng.NextBelow(rules.Stars.Sum(s => s.Frequency));
        foreach (var star in rules.Stars)
        {
            if (roll < star.Frequency) return star;
            roll -= star.Frequency;
        }
        return rules.Stars[^1];
    }

    /// <summary>Tire la nature d'un élément. La géante n'apparaît qu'en zone froide ; la lune suit une planète ou une géante.</summary>
    private static BodyKind DrawKind(GenerationRules rules, StarDef star, int nextRank, bool moonAllowed, ref RngStream rng)
    {
        var weights = rules.Weights;
        int giant = star.ZoneOf(nextRank) == OrbitZone.Cold ? weights.GasGiant : 0;
        int moon = moonAllowed ? weights.Moon : 0;
        int roll = rng.NextBelow(weights.Planet + weights.Asteroids + giant + moon);
        if (roll < weights.Planet) return BodyKind.Planet;
        roll -= weights.Planet;
        if (roll < weights.Asteroids) return BodyKind.AsteroidField;
        roll -= weights.Asteroids;
        return roll < giant ? BodyKind.GasGiant : BodyKind.Moon;
    }

    /// <summary>Planète ou lune tirée : richesse, gravité, atmosphère puis type (n° 1846, 1847).</summary>
    private static Body Solid(string id, BodyKind kind, int rank, OrbitZone zone, int size, StarDef star, GenerationRules rules, ref RngStream rng)
    {
        int richness = Richness(star, rules, ref rng);
        int gravity = Gravity(size, richness);
        bool air = gravity >= rules.Atmosphere.Of(zone);
        var type = TypeOf(zone, air, rules, ref rng);
        return new Body(id, kind, rank, zone, type)
        {
            Size = size, Richness = richness, Gravity = gravity, Atmosphere = air,
            Biomes = Weighted(type, gravity, rules, ref rng),
        };
    }

    /// <summary>La planète imposée d'une capitale (n° 1850) : rien n'est tiré.</summary>
    private static Body Imposed(string id, OrbitZone zone, GenerationRules rules)
    {
        var start = rules.Capital;
        int gravity = Gravity(start.Size, start.Richness);
        return new Body(id, BodyKind.Planet, start.Rank, zone, start.Type)
        {
            Size = start.Size, Richness = start.Richness, Gravity = gravity, Atmosphere = gravity >= rules.Atmosphere.Of(zone),
            // Une planète moyenne : l'archétype de son type, sans pondération.
            Biomes = rules.ArchetypeOf(start.Type)?.Shares ?? [],
        };
    }

    /// <summary>Gravité = 50 + 5 × (taille − 12) + (richesse − 50) ÷ 5, en entiers, de 0 à 100. Elle ne se tire pas (n° 1846).</summary>
    public static int Gravity(int size, int richness) => Math.Clamp(50 + 5 * (size - 12) + (richness - 50) / 5, 0, 100);

    private static int Richness(StarDef star, GenerationRules rules, ref RngStream rng) =>
        Math.Clamp(Between(rules.RichnessMin, rules.RichnessMax, ref rng) + star.Mineral, 0, 100);

    /// <summary>Type d'un corps solide : froid, glacé ; sans air, stérile ; sinon tiré parmi les types de sa zone (n° 1847).</summary>
    private static BodyType TypeOf(OrbitZone zone, bool air, GenerationRules rules, ref RngStream rng)
    {
        if (zone == OrbitZone.Cold) return BodyType.Frozen;
        if (!air) return BodyType.Barren;
        var shares = rules.Types.Where(t => t.Zone == zone).ToList();
        int roll = rng.NextBelow(shares.Sum(t => t.Share));
        foreach (var share in shares)
        {
            if (roll < share.Share) return share.Type;
            roll -= share.Share;
        }
        return shares[^1].Type;
    }

    /// <summary>
    /// Part des biomes d'un corps (n° 1856) : chaque part de l'archétype varie au hasard de ±25 % de sa valeur, la
    /// montagne perd 2 % de sa part par point de gravité au-dessus de 50 et en gagne autant en dessous, puis le total
    /// est ramené à 100. Les points perdus à l'arrondi vont aux plus grands restes, dans l'ordre de l'archétype.
    /// </summary>
    private static IReadOnlyList<BiomeShare> Weighted(BodyType type, int gravity, GenerationRules rules, ref RngStream rng)
    {
        if (rules.ArchetypeOf(type) is not { } archetype) return [];
        var w = rules.Weighting;
        var raw = new List<long>();
        foreach (var share in archetype.Shares)
        {
            long value = share.Share * (100L - w.Swing + rng.NextBelow(2 * w.Swing + 1));
            if (share.Biome == Biome.Mountain)
                value = value * Math.Max(0, 100 - w.MountainPerGravityPoint * (gravity - 50)) / 100;
            raw.Add(value);
        }

        long total = raw.Sum();
        if (total == 0) return archetype.Shares;
        var shares = raw.Select(v => (int)(v * 100 / total)).ToList();
        int missing = 100 - shares.Sum();
        foreach (int i in Enumerable.Range(0, raw.Count).OrderByDescending(i => raw[i] * 100 % total).ThenBy(i => i).Take(missing))
            shares[i]++;
        return archetype.Shares.Select((s, i) => new BiomeShare(s.Biome, shares[i])).Where(s => s.Share > 0).ToList();
    }

    private static int Between(int min, int max, ref RngStream rng) => min + rng.NextBelow(max - min + 1);

    private static int Pick(IReadOnlyList<int> values, ref RngStream rng) => values[rng.NextBelow(values.Count)];
}
