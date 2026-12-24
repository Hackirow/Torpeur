namespace SpaceOpera.Tests;

using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>Centrales solaire et éolienne : le soleil et le vent du lieu dans leur rendement (n° 1849, 1914).</summary>
public class ClimateTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs = BuildingLoader.Load(Path.Combine(DataDir, "buildings.json"));
    private static readonly GenerationRules Rules = GenerationLoader.Load(Path.Combine(DataDir, "generation.json"));

    /// <summary>
    /// La tranche 2, où la planète de A est déplacée sur un corps écrit à la main dans son système : une étoile, une
    /// zone, une gravité, avec ou sans atmosphère.
    /// </summary>
    private static (World World, Planet Planet) On(StarKind star, OrbitZone zone, int gravity, bool air, string plant)
    {
        string json = File.ReadAllText(Path.Combine(DataDir, "situations", "tranche2.json")).Replace("\"body\": \"a1-3\"", "\"body\": \"a1-1\"");
        var world = SituationLoader.Parse(json);
        var system = world.System("a1");
        system.Star = star;
        system.Bodies.Add(new Body("a1-1", BodyKind.Planet, 1, zone, BodyType.Barren) { Gravity = gravity, Atmosphere = air });
        var planet = world.Planet("a1-prime");
        planet.Buildings.RemoveAll(b => b.Kind.StartsWith("plant.", StringComparison.Ordinal));
        planet.Buildings.Insert(0, new Building { Id = "a1-prime-plant", Kind = plant, Teams = 10 });
        return (world, planet);
    }

    [Theory]
    [InlineData(StarKind.Yellow, OrbitZone.Temperate, 0)]
    [InlineData(StarKind.Red, OrbitZone.Temperate, -20)]
    [InlineData(StarKind.Blue, OrbitZone.Hot, 100)]
    [InlineData(StarKind.Red, OrbitZone.Cold, -80)]
    public void A_solar_plant_follows_the_sun_of_its_place(StarKind star, OrbitZone zone, int bonus)
    {
        var (world, planet) = On(star, zone, 50, true, "plant.solar");
        Assert.Equal(bonus, new ProductionSystem(world, Defs, Rules).ClimateBonus(planet, Defs["plant.solar"]));
    }

    [Theory]
    [InlineData(50, true, 0)]
    [InlineData(70, true, 40)]
    [InlineData(30, true, -40)]
    [InlineData(70, false, -100)]   // sans atmosphère, aucun vent
    public void A_wind_plant_follows_the_wind_of_its_place(int gravity, bool air, int bonus)
    {
        var (world, planet) = On(StarKind.Yellow, OrbitZone.Temperate, gravity, air, "plant.wind");
        Assert.Equal(bonus, new ProductionSystem(world, Defs, Rules).ClimateBonus(planet, Defs["plant.wind"]));
    }

    [Fact]
    public void A_weak_sun_starves_the_grid_and_goes_to_the_journal()
    {
        // Sous une rouge en zone froide, la centrale solaire rend 20 % : la grille ne suit plus.
        var (dim, _) = On(StarKind.Red, OrbitZone.Cold, 50, true, "plant.solar");
        var journal = new BattleJournal();
        var raised = new List<string>();
        new ProductionSystem(dim, Defs, Rules).RunCycle(0, journal, i => raised.Add(i.Kind.Id));

        Assert.Contains("shortage", raised);
        var applied = journal.Events.Single(e => e.Type == "ClimateApplied:Sun" && e.Source == 0);
        Assert.Equal([10, -80], applied.Values);

        // Sur la planète de départ (soleil 50), rien ne change.
        var (fair, _) = On(StarKind.Yellow, OrbitZone.Temperate, 50, true, "plant.solar");
        var calm = new List<string>();
        new ProductionSystem(fair, Defs, Rules).RunCycle(0, new BattleJournal(), i => calm.Add(i.Kind.Id));
        Assert.DoesNotContain("shortage", calm);
    }

    [Fact]
    public void Without_a_body_or_without_rules_the_climate_does_nothing()
    {
        var (world, planet) = On(StarKind.Blue, OrbitZone.Hot, 50, true, "plant.solar");
        Assert.Equal(0, new ProductionSystem(world, Defs).ClimateBonus(planet, Defs["plant.solar"]));
        // Un édifice qui n'est pas une centrale ne suit pas le climat.
        Assert.Equal(0, new ProductionSystem(world, Defs, Rules).ClimateBonus(planet, Defs["farm"]));

        // Tant que le système n'est ni écrit ni tiré, la planète ne connaît pas son élément.
        var untouched = SituationLoader.Load(Path.Combine(DataDir, "situations", "tranche2.json"));
        Assert.Equal(0, new ProductionSystem(untouched, Defs, Rules).ClimateBonus(untouched.Planet("a1-prime"), Defs["plant.solar"]));
    }

    [Fact]
    public void Only_a_power_plant_may_follow_the_climate()
    {
        string json = File.ReadAllText(Path.Combine(DataDir, "buildings.json")).Replace("\"id\": \"farm\",", "\"id\": \"farm\", \"climate\": \"sun\",");
        Assert.Throws<CatalogException>(() => BuildingLoader.Parse(json));
    }
}
