namespace SpaceOpera.Tests;

using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Vaisseaux durables dans l'état de partie et entraînement (n° 1815, 1818, 1819).</summary>
public class FleetInWorldTests
{
    private static string Path2() => Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json");

    private static World Tranche2() => SituationLoader.Load(Path2());

    [Fact]
    public void Tranche2_gives_each_major_nation_a_force_of_three_ships_of_the_catalogue()
    {
        var world = Tranche2();
        Assert.Equal(6, world.Ships.Count);
        Assert.All(world.Forces, f => Assert.Equal(3, world.ShipsOf(f).Count()));
        Assert.All(world.Ships, s => Assert.Contains(s.Design, TestData.Catalog.Designs.Keys));
    }

    [Fact]
    public void A_crew_at_home_trains_two_points_a_cycle_up_to_its_cap()
    {
        var world = Tranche2();
        world.Ship(3).Crew.TrainingCap = 15;
        var orchestrator = new Orchestrator(world, [CrewTraining.For(world)], SceneRoutes.Empty, []);

        orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal(12, world.Ship(2).Crew.Experience);

        orchestrator.Advance(TurnStep.Phase);
        Assert.Equal(30, world.Ship(2).Crew.Experience);
        Assert.Equal(15, world.Ship(3).Crew.Experience);
        Assert.Equal(30, world.Ship(1).Crew.Experience);
    }

    [Fact]
    public void A_crew_underway_or_abroad_does_not_train()
    {
        var world = Tranche2();
        var movement = new MovementSystem(world);
        var options = new InterruptOptions().Disable(InterruptKind.Arrival).Disable(InterruptKind.Contact);
        var orchestrator = new Orchestrator(world, [movement, CrewTraining.For(world)], SceneRoutes.Empty, [], options);
        movement.Order("force-a", "c5", orchestrator.Journal);

        orchestrator.Advance(TurnStep.Phase);

        Assert.Equal("c5", world.Force("force-a").Location);
        Assert.All(world.ShipsOf(world.Force("force-a")), s => Assert.Equal("c5", s.Location));
        Assert.Equal(10, world.Ship(2).Crew.Experience);
        Assert.Equal(30, world.Ship(5).Crew.Experience);
    }

    [Fact]
    public void Ships_survive_a_save_with_their_crew_and_career()
    {
        var world = Tranche2();
        world.Ship(1).Career.Add(new CareerEntry(3, "battle", 7));
        world.Ship(1).Fate = ShipFate.Wreck;
        var again = SituationLoader.Parse(SituationLoader.Save(world));
        Assert.Equal(ShipFate.Wreck, again.Ship(1).Fate);
        Assert.Equal(new CareerEntry(3, "battle", 7), Assert.Single(again.Ship(1).Career));
        Assert.Equal(10, again.Ship(2).Crew.Experience);
    }

    [Theory]
    [InlineData("\"assignment\": \"force-a\"", "\"assignment\": \"force-b\"", "affectation ou lieu différent")]
    [InlineData("\"ships\": [1, 2, 3]", "\"ships\": [1, 2, 9]", "vaisseau inconnu 9")]
    public void A_ship_out_of_step_with_its_force_is_refused(string from, string to, string fault)
    {
        string json = File.ReadAllText(Path2());
        int at = json.IndexOf(from, StringComparison.Ordinal);
        Assert.True(at >= 0);
        var error = Assert.Throws<CatalogException>(() => SituationLoader.Parse(json[..at] + to + json[(at + from.Length)..]));
        Assert.Contains(error.Errors, e => e.Contains(fault, StringComparison.Ordinal));
    }
}
