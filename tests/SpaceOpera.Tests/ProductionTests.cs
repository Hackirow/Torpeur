namespace SpaceOpera.Tests;

using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Production des édifices (n° 1276, 1319, 1333, 1336, 1528, 1529, 1541, 1586).</summary>
public class ProductionTests
{
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs =
        BuildingLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "buildings.json"));

    private static World WorldWith(Planet planet) => new()
    {
        Id = "test", Seed = 1, Constellations = [], Systems = [], Tunnels = [], Nations = [], Regions = [], Planets = [planet],
    };

    private static Planet PlanetWith(params Building[] buildings) =>
        new() { Id = "p", Name = "P", System = "s", Buildings = [.. buildings] };

    private static Building Plant(int teams = 100) => new() { Id = "plant", Kind = "plant.renewable", Teams = teams };

    private static List<Interrupt> Run(World world, int cycles, BattleJournal? journal = null)
    {
        var system = new ProductionSystem(world, Defs);
        var raised = new List<Interrupt>();
        for (int c = 0; c < cycles; c++) system.RunCycle(c, journal ?? new BattleJournal(), raised.Add);
        return raised;
    }

    [Fact]
    public void A_farm_yields_its_base_times_its_fertility_over_a_shift()
    {
        var planet = PlanetWith(Plant(), new Building { Id = "farm", Kind = "farm", Teams = 10, Fertility = 70 });
        Run(WorldWith(planet), 10);
        // 2 000 par équipe et par shift × 10 équipes × 70 % de fertilité.
        Assert.Equal(14000, planet.Stock("organic"));
    }

    [Fact]
    public void A_building_without_staff_produces_nothing()
    {
        var planet = PlanetWith(Plant(), new Building { Id = "farm", Kind = "farm", Teams = 0, Fertility = 100 });
        Run(WorldWith(planet), 10);
        Assert.Equal(0, planet.Stock("organic"));
    }

    [Fact]
    public void A_cantina_turns_organic_into_meals_at_the_rate_of_its_sheet()
    {
        var planet = PlanetWith(Plant(), new Building { Id = "cantina", Kind = "cantina.meal", Teams = 2 });
        planet.Add("organic", 10000);
        Run(WorldWith(planet), 10);
        Assert.Equal(0, planet.Stock("organic"));
        Assert.Equal(8000, planet.Stock("meal"));
    }

    [Fact]
    public void A_shortage_upstream_limits_downstream_and_is_raised_once()
    {
        var planet = PlanetWith(Plant(), new Building { Id = "cantina", Kind = "cantina.meal", Teams = 2 });
        planet.Add("organic", 1500);
        var raised = Run(WorldWith(planet), 10);
        // Besoin : 1 000 par cycle. Cycle 0 servi en entier, cycle 1 à moitié, puis plus rien.
        Assert.Equal(0, planet.Stock("organic"));
        Assert.Equal(1200, planet.Stock("meal"));
        var shortage = Assert.Single(raised);
        Assert.Equal((InterruptKind.Shortage, 1L, "cantina"), (shortage.Kind, shortage.Cycle, shortage.Detail));
    }

    [Fact]
    public void A_power_shortage_serves_every_building_at_the_same_rate()
    {
        // 20 équipes demandent 200 énergie par cycle ; 1 équipe de centrale en donne 100 : la grille sert à 50 % (n° 1854).
        var planet = PlanetWith(Plant(1), new Building { Id = "farm", Kind = "farm", Teams = 20, Fertility = 100 });
        Run(WorldWith(planet), 10);
        Assert.Equal(20000, planet.Stock("organic"));
    }

    [Fact]
    public void The_energy_of_a_recipe_adds_to_the_base_consumption()
    {
        // Raffinerie : 100 de base et 200 de recette par équipe et par shift (n° 1336). 4 équipes demandent 1 200,
        // 1 équipe de centrale donne 1 000 : la grille sert à 83 %.
        var planet = PlanetWith(Plant(1), new Building { Id = "refinery", Kind = "refinery", Teams = 4 });
        planet.Stocks["gas"] = 100_000;
        Run(WorldWith(planet), 10);
        Assert.Equal(3320, planet.Stock("condensate"));
    }

    [Fact]
    public void Sun_and_wind_reach_a_plant_through_its_modifier()
    {
        // Une centrale à MOD 50 (n° 1849) donne la moitié : 500 pour 1 000 demandés par 10 équipes de ferme.
        var plant = Plant(1);
        plant.Modifier = 50;
        var planet = PlanetWith(plant, new Building { Id = "farm", Kind = "farm", Teams = 10, Fertility = 100 });
        Run(WorldWith(planet), 10);
        Assert.Equal(10000, planet.Stock("organic"));
    }

    [Fact]
    public void A_deposit_yields_at_its_rate_runs_out_and_raises_a_depletion()
    {
        var mine = new Building { Id = "mine", Kind = "mine", Teams = 2, Deposit = new Deposit { Stock = 2500, Rate = 80 } };
        var planet = PlanetWith(Plant(), mine);
        var raised = Run(WorldWith(planet), 10);
        // 5 000 × 2 équipes × 80 % ÷ 10 cycles = 800 par cycle : 800, 800, 800, puis les 100 qui restent.
        Assert.Equal(2500, planet.Stock("mineral"));
        Assert.Equal(0, mine.Deposit!.Stock);
        Assert.Contains(raised, i => i.Kind == InterruptKind.Depletion && i.Cycle == 3);
    }

    [Fact]
    public void A_modifier_adds_to_the_yield_and_is_bounded_at_200()
    {
        var planet = PlanetWith(Plant(), new Building { Id = "farm", Kind = "farm", Teams = 10, Fertility = 100, Modifier = 350 });
        Run(WorldWith(planet), 10);
        Assert.Equal(40000, planet.Stock("organic"));
    }

    [Fact]
    public void Every_term_of_the_formula_goes_to_the_journal()
    {
        var journal = new BattleJournal();
        var planet = PlanetWith(Plant(), new Building { Id = "farm", Kind = "farm", Teams = 10, Fertility = 70 });
        Run(WorldWith(planet), 1, journal);
        var produced = Assert.Single(journal.Events, e => e.Type == "Produced:organic");
        Assert.Equal([20000.0, 70.0, 100.0, 1400.0], produced.Values);
    }

    [Fact]
    public void The_first_planet_of_tranche2_feeds_its_industry_for_a_phase_and_the_second_runs_short_of_organic()
    {
        // La planète de A se suffit ; celle de B manque de fermes et dépend du marché (n° 1838).
        var world = SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));
        // Chaque nation mineure a aussi sa planète, pour remplir la caisse de la ligue (n° 1868).
        Assert.Equal(5, world.Planets.Count);
        var raised = Run(world, 40);
        Assert.NotEmpty(raised);
        Assert.All(raised, i => Assert.Equal("b1", i.Place));
        Assert.All(world.Planets, p => Assert.All(p.Stocks, s => Assert.True(s.Value >= 0, $"{p.Id} : {s.Key} négatif")));
        var a = world.Planet("a1-prime");
        Assert.True(a.Stock("meal") > 0 && a.Stock("ammo") > 0 && a.Stock("condensate") > 0 && a.Stock("goods") > 0);
    }

    [Fact]
    public void An_unknown_building_kind_is_refused()
    {
        var planet = PlanetWith(new Building { Id = "x", Kind = "palace", Teams = 1 });
        Assert.Throws<ArgumentException>(() => new ProductionSystem(WorldWith(planet), Defs));
    }
}
