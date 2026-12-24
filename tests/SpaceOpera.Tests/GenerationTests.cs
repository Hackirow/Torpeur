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
        Assert.Equal(world.System("a3").Bodies, again.System("a3").Bodies);
        Assert.Equal(world.System("a3").Star, again.System("a3").Star);

        // Une planète posée sur une géante gazeuse, ou sur un élément qui n'existe pas, est refusée.
        string json = SituationLoader.Save(world).Replace("\"body\": \"a1-3\"", "\"body\": \"a1-9\"");
        Assert.Throws<CatalogException>(() => SituationLoader.Parse(json));
    }

    [Fact]
    public void Rules_whose_shares_do_not_add_up_are_refused()
    {
        string json = File.ReadAllText(Path.Combine(DataDir, "generation.json"));
        Assert.Throws<CatalogException>(() => GenerationLoader.Parse(json.Replace("\"frequency\": 30, \"hotRanks\": 0", "\"frequency\": 40, \"hotRanks\": 0")));
        Assert.Throws<CatalogException>(() => GenerationLoader.Parse(json.Replace("\"type\": \"volcanic\", \"share\": 50", "\"type\": \"volcanic\", \"share\": 40")));
    }
}
