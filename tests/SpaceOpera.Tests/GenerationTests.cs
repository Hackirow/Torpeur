namespace SpaceOpera.Tests;

using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>Génération des systèmes stellaires (n° 1844 à 1847, 1850).</summary>
public class GenerationTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly GenerationRules Rules = GenerationLoader.Load(Path.Combine(DataDir, "generation.json"));

    /// <summary>La situation de la tranche 2, avec une autre graine si on en donne une.</summary>
    private static World Tranche2(ulong? seed = null)
    {
        string json = File.ReadAllText(Path.Combine(DataDir, "situations", "tranche2.json"));
        if (seed is not null) json = json.Replace("\"seed\": 20261222", $"\"seed\": {seed}");
        return SituationLoader.Parse(json);
    }

    private static World Generated(ulong? seed = null)
    {
        var world = Tranche2(seed);
        SystemGenerator.Fill(world, Rules);
        return world;
    }

    /// <summary>Tous les systèmes tirés sur cinquante graines : assez pour voir chaque étoile et chaque cas.</summary>
    private static IEnumerable<(World World, StarSystem System)> Many() =>
        Enumerable.Range(1, 50).Select(seed => Generated((ulong)seed)).SelectMany(w => w.Systems.Select(s => (w, s)));

    [Fact]
    public void The_same_seed_gives_the_same_galaxy_and_another_seed_another_one()
    {
        Assert.Equal(SituationLoader.Save(Generated()), SituationLoader.Save(Generated()));
        Assert.NotEqual(SituationLoader.Save(Generated(1)), SituationLoader.Save(Generated(2)));
    }

    [Fact]
    public void Every_system_gets_a_star_and_six_elements_from_the_nearest_to_the_farthest()
    {
        foreach (var (_, system) in Many())
        {
            Assert.NotNull(system.Star);
            Assert.Equal(Rules.Elements, system.Bodies.Count);
            Assert.Equal(system.Bodies.Select(b => b.Rank).Order(), system.Bodies.Select(b => b.Rank));
            // Deux lunes au plus : un système a donc quatre à six orbites (n° 1845).
            Assert.InRange(system.Bodies.Count(b => b.Kind == BodyKind.Moon), 0, Rules.MaxMoons);
            Assert.InRange(system.Bodies.Max(b => b.Rank), 4, 6);
            Assert.Equal(system.Bodies.Count, system.Bodies.Select(b => b.Id).Distinct().Count());
        }
    }

    [Fact]
    public void A_moon_shares_the_orbit_and_the_zone_of_the_planet_it_follows()
    {
        int moons = 0;
        foreach (var (_, system) in Many())
            for (int i = 0; i < system.Bodies.Count; i++)
            {
                if (system.Bodies[i].Kind != BodyKind.Moon) continue;
                moons++;
                var parent = system.Bodies[i - 1];
                Assert.Contains(parent.Kind, new[] { BodyKind.Planet, BodyKind.GasGiant });
                Assert.Equal(parent.Rank, system.Bodies[i].Rank);
                Assert.Equal(parent.Zone, system.Bodies[i].Zone);
                Assert.Contains(system.Bodies[i].Size, Rules.MoonSizes);
            }
        Assert.True(moons > 0);
    }

    [Fact]
    public void The_star_sets_the_zones_and_a_binary_always_starts_with_asteroids()
    {
        var seen = new HashSet<StarKind>();
        foreach (var (_, system) in Many())
        {
            var star = Rules.Star(system.Star!.Value);
            seen.Add(star.Kind);
            Assert.All(system.Bodies, b => Assert.Equal(star.ZoneOf(b.Rank), b.Zone));
            // La géante gazeuse n'apparaît qu'en zone froide.
            Assert.All(system.Bodies.Where(b => b.Kind == BodyKind.GasGiant), b => Assert.Equal(OrbitZone.Cold, b.Zone));
            if (star.FirstRankAsteroids) Assert.Equal(BodyKind.AsteroidField, system.Bodies[0].Kind);
        }
        Assert.Equal(5, seen.Count);
        // Une rouge n'a aucun rang chaud ; une bleue n'a qu'un rang froid, le sixième.
        Assert.Equal(OrbitZone.Temperate, Rules.Star(StarKind.Red).ZoneOf(1));
        Assert.Equal(OrbitZone.Temperate, Rules.Star(StarKind.Blue).ZoneOf(5));
        Assert.Equal(OrbitZone.Cold, Rules.Star(StarKind.Blue).ZoneOf(6));
    }

    [Theory]
    [InlineData(12, 50, 50)]
    [InlineData(16, 70, 74)]   // 50 + 5 × 4 + 20 ÷ 5
    [InlineData(8, 30, 26)]    // 50 − 5 × 4 − 20 ÷ 5
    [InlineData(6, 10, 12)]
    public void Gravity_comes_from_size_and_richness_without_any_draw(int size, int richness, int gravity) =>
        Assert.Equal(gravity, SystemGenerator.Gravity(size, richness));

    [Fact]
    public void Gravity_and_zone_decide_the_atmosphere_and_the_type_follows()
    {
        foreach (var (_, system) in Many())
            foreach (var body in system.Bodies)
            {
                var star = Rules.Star(system.Star!.Value);
                switch (body.Kind)
                {
                    case BodyKind.GasGiant:
                        Assert.Equal(BodyType.GasGiant, body.Type);
                        break;
                    case BodyKind.AsteroidField:
                        // Un champ d'astéroïdes n'a jamais d'atmosphère.
                        Assert.False(body.Atmosphere);
                        Assert.Equal(BodyType.AsteroidField, body.Type);
                        Assert.InRange(body.Richness, Math.Max(0, Rules.RichnessMin + star.Mineral), Rules.RichnessMax + star.Mineral);
                        break;
                    default:
                        Assert.Equal(SystemGenerator.Gravity(body.Size, body.Richness), body.Gravity);
                        Assert.Equal(body.Gravity >= Rules.Atmosphere.Of(body.Zone), body.Atmosphere);
                        if (body.Zone == OrbitZone.Cold) Assert.Equal(BodyType.Frozen, body.Type);
                        else if (!body.Atmosphere) Assert.Equal(BodyType.Barren, body.Type);
                        else Assert.Contains(Rules.Types, t => t.Zone == body.Zone && t.Type == body.Type);
                        break;
                }
            }
    }

    [Fact]
    public void The_capital_of_each_nation_gets_the_guaranteed_start()
    {
        foreach (ulong seed in new ulong[] { 1, 2, 3, 20261222 })
        {
            var world = Generated(seed);
            foreach (var nation in world.Nations)
            {
                var capital = world.System(nation.Capital);
                Assert.Equal(StarKind.Yellow, capital.Star);
                var home = capital.Bodies.Single(b => b.Kind != BodyKind.Moon && b.Rank == 3);
                Assert.Equal((BodyKind.Planet, BodyType.Temperate, 12, 50, 50, true),
                    (home.Kind, home.Type, home.Size, home.Richness, home.Gravity, home.Atmosphere));
            }
        }
    }

    [Fact]
    public void A_system_written_by_hand_is_left_as_it_is()
    {
        var world = Tranche2();
        var written = world.System("a2");
        written.Star = StarKind.Blue;
        written.Bodies.Add(new Body("a2-1", BodyKind.Planet, 1, OrbitZone.Hot, BodyType.Volcanic));

        int drawn = SystemGenerator.Fill(world, Rules);

        Assert.Equal(world.Systems.Count - 1, drawn);
        Assert.Equal(StarKind.Blue, written.Star);
        Assert.Single(written.Bodies);
        // Tirer une seconde fois ne change plus rien.
        Assert.Equal(0, SystemGenerator.Fill(world, Rules));
    }

    [Fact]
    public void Every_draw_goes_to_the_journal_with_its_cause()
    {
        var world = Tranche2();
        var journal = new BattleJournal();

        SystemGenerator.Fill(world, Rules, journal);

        var stars = journal.Events.Where(e => e.Type.StartsWith("StarDrawn:", StringComparison.Ordinal)).ToList();
        var bodies = journal.Events.Where(e => e.Type.StartsWith("BodyDrawn:", StringComparison.Ordinal)).ToList();
        Assert.Equal(world.Systems.Count, stars.Count);
        Assert.Equal(world.Systems.Count * Rules.Elements, bodies.Count);
        Assert.All(bodies, b => Assert.Contains(stars, s => s.Id == b.Cause && s.Source == b.Source));
    }

    [Fact]
    public void A_generated_galaxy_is_saved_with_the_game_and_its_planets_sit_on_solid_bodies()
    {
        var world = Generated();
        Assert.Empty(SituationValidator.Validate(world));
        Assert.All(world.Planets, p => Assert.Contains(world.System(p.System).Bodies, b => b.Id == p.Body));

        var again = SituationLoader.Parse(SituationLoader.Save(world));
        Assert.Equal(SituationLoader.Save(world), SituationLoader.Save(again));
        Assert.Equal(world.System("a3").Star, again.System("a3").Star);
        Assert.Equal(world.System("a3").Bodies.Select(b => b.Id), again.System("a3").Bodies.Select(b => b.Id));

        // Une planète posée sur une géante gazeuse, ou sur un élément qui n'existe pas, est refusée.
        string json = SituationLoader.Save(world).Replace("\"body\": \"a1-3\"", "\"body\": \"a1-9\"");
        Assert.Throws<CatalogException>(() => SituationLoader.Parse(json));
    }

    [Fact]
    public void The_biomes_of_a_body_follow_its_type_and_add_up_to_a_hundred()
    {
        foreach (var (_, system) in Many())
            foreach (var body in system.Bodies)
            {
                if (body.Kind == BodyKind.GasGiant)
                {
                    // Aucun district sur une géante gazeuse.
                    Assert.Empty(body.Biomes);
                    continue;
                }
                var archetype = Rules.ArchetypeOf(body.Type)!;
                Assert.Equal(100, body.Biomes.Sum(b => b.Share));
                Assert.All(body.Biomes, b => Assert.Contains(archetype.Shares, a => a.Biome == b.Biome));
                Assert.All(body.Biomes, b => Assert.True(b.Share > 0));
            }
    }

    [Fact]
    public void Each_share_moves_around_its_archetype_and_gravity_wears_the_mountains_down()
    {
        // Planètes tempérées : la plaine reste autour de ses 35 % ; la montagne est plus rare sous forte gravité.
        var temperate = Many().SelectMany(x => x.System.Bodies)
            .Where(b => b.Type == BodyType.Temperate && !(b.Size == 12 && b.Richness == 50)).ToList();
        Assert.True(temperate.Count > 50);
        Assert.InRange(temperate.Average(b => b.ShareOf(Biome.Plain)), 30, 40);
        Assert.Contains(temperate, b => b.ShareOf(Biome.Plain) != 35);
        double heavy = temperate.Where(b => b.Gravity >= 60).Average(b => b.ShareOf(Biome.Mountain));
        double light = temperate.Where(b => b.Gravity <= 45).Average(b => b.ShareOf(Biome.Mountain));
        Assert.True(light > heavy, $"montagne : {light} sous faible gravité, {heavy} sous forte gravité");
    }

    [Fact]
    public void The_guaranteed_start_is_an_average_temperate_planet()
    {
        var world = Generated();
        var star = Rules.Star(StarKind.Yellow);
        var home = world.System("a1").Bodies.Single(b => b.Id == "a1-3");

        // L'archétype tel quel, sans pondération.
        Assert.Equal(Rules.ArchetypeOf(BodyType.Temperate)!.Shares, home.Biomes);
        // Plaine : 70 + 10 de zone tempérée ; eau : 0 + 10 ; sans écart de gravité.
        Assert.Equal(80, BodyValues.Habitability(home, star, Biome.Plain, Rules));
        Assert.Equal(10, BodyValues.Habitability(home, star, Biome.Water, Rules));
        Assert.Equal(70, BodyValues.Fertility(home, star, Biome.Plain, Rules));
        // Qualité : moyenne des seuls districts de terre, (35×80 + 20×70 + 10×40 + 5×30 + 5×20 + 5×40) ÷ 80.
        Assert.Equal(63, BodyValues.Quality(home, star, Rules));
        Assert.Equal(50, BodyValues.Sun(home, star, Rules));
        Assert.Equal(50, BodyValues.Wind(home));
    }

    [Fact]
    public void Star_zone_gravity_and_air_correct_the_values_of_a_district()
    {
        var red = Rules.Star(StarKind.Red);
        var blue = Rules.Star(StarKind.Blue);
        var heavy = new Body("x-1", BodyKind.Planet, 1, OrbitZone.Hot, BodyType.Arid) { Gravity = 70, Atmosphere = true };
        var airless = new Body("x-2", BodyKind.Planet, 2, OrbitZone.Hot, BodyType.Barren) { Gravity = 40 };

        // Plaine sous une rouge, en zone chaude, à 20 points de gravité de la moyenne : 70 − 5 − 10 − 10.
        Assert.Equal(45, BodyValues.Habitability(heavy, red, Biome.Plain, Rules));
        Assert.Equal(60, BodyValues.Fertility(heavy, red, Biome.Plain, Rules));
        // Sans atmosphère : −20 d'habitabilité, et aucune fertilité.
        Assert.Equal(70 - 10 - 10 - 20 - 5, BodyValues.Habitability(airless, blue, Biome.Plain, Rules));
        Assert.Equal(0, BodyValues.Fertility(airless, blue, Biome.Plain, Rules));
        Assert.Equal(0, BodyValues.Wind(airless));
        // Les valeurs restent entre 0 et 100.
        Assert.Equal(0, BodyValues.Habitability(airless, blue, Biome.Ice, Rules));
    }

    [Theory]
    [InlineData(StarKind.Yellow, OrbitZone.Temperate, 0)]
    [InlineData(StarKind.Red, OrbitZone.Temperate, -20)]
    [InlineData(StarKind.Blue, OrbitZone.Hot, 100)]
    [InlineData(StarKind.Red, OrbitZone.Cold, -80)]
    public void Sun_weighs_two_percent_per_point_in_the_output_of_a_solar_plant(StarKind kind, OrbitZone zone, int mod)
    {
        var star = Rules.Star(kind);
        var body = new Body("x-1", BodyKind.Planet, 1, zone, BodyType.Barren);
        Assert.Equal(mod, BodyValues.ModOf(BodyValues.Sun(body, star, Rules), Rules));
    }

    [Fact]
    public void About_a_third_of_the_drawn_systems_hold_a_world_worth_settling()
    {
        // Contrôle de la page CAR : 34 % des systèmes tirés ont un monde de qualité 50 ou plus.
        var drawn = Many().Where(x => x.World.Nations.All(n => n.Capital != x.System.Id)).ToList();
        int good = drawn.Count(x => x.System.Bodies.Any(b => BodyValues.Quality(b, Rules.Star(x.System.Star!.Value), Rules) >= 50));
        Assert.InRange(100.0 * good / drawn.Count, 25, 45);
    }

    [Fact]
    public void Rules_whose_shares_do_not_add_up_are_refused()
    {
        string json = File.ReadAllText(Path.Combine(DataDir, "generation.json"));
        Assert.Throws<CatalogException>(() => GenerationLoader.Parse(json.Replace("\"frequency\": 30, \"hotRanks\": 0", "\"frequency\": 40, \"hotRanks\": 0")));
        Assert.Throws<CatalogException>(() => GenerationLoader.Parse(json.Replace("\"type\": \"volcanic\", \"share\": 50", "\"type\": \"volcanic\", \"share\": 40")));
        Assert.Throws<CatalogException>(() => GenerationLoader.Parse(json.Replace("\"biome\": \"desert\", \"share\": 60", "\"biome\": \"desert\", \"share\": 50")));
    }
}
