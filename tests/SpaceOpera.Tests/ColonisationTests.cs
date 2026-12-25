namespace SpaceOpera.Tests;

using SpaceOpera.Core.Colonisation;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Colonisation d'un système sauvage (n° 1851).</summary>
public class ColonisationTests
{
    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    private static (Orchestrator, MovementSystem) Loop(World world)
    {
        var movement = new MovementSystem(world);
        var options = new InterruptOptions().Disable(InterruptKind.Arrival).Disable(InterruptKind.Contact)
            .Disable(ColonisationSystem.ProvinceFounded);
        return (new Orchestrator(world, [movement, new ColonisationSystem(world)], SceneRoutes.Empty, [], options), movement);
    }

    /// <summary>Pose une force dans un système, sans trajet.</summary>
    private static void Place(World world, string force, string system)
    {
        world.Force(force).Location = system;
        foreach (var ship in world.ShipsOf(world.Force(force))) ship.Location = system;
    }

    [Fact]
    public void A_force_with_a_colony_ship_founds_a_colony_that_becomes_a_province_after_ten_cycles()
    {
        var world = Tranche2();
        Assert.True(world.System("a6").IsWild);
        Place(world, "force-a", "a6");
        var (orchestrator, _) = Loop(world);

        orchestrator.Advance(TurnStep.Cycle);
        var colony = Assert.Single(world.Colonies);
        Assert.Equal(("a6", "nation-a", 10), (colony.System, colony.Nation, colony.CyclesLeft));
        Assert.Equal(0, world.Force("force-a").ColonyShips);

        for (int cycle = 0; cycle < 9; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Assert.True(world.System("a6").IsWild);

        orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal("nation-a", world.System("a6").Owner);
        Assert.Empty(world.Colonies);
        Assert.Contains(orchestrator.Journal.Events, e => e.Type == "ProvinceFounded");
        // A a déjà une région dans sa constellation : pas de région nouvelle.
        Assert.Single(world.Regions, r => r.Nation == "nation-a" && r.Constellation == "alpha");
        Assert.Empty(SituationValidator.Validate(world));
    }

    [Fact]
    public void A_colony_alone_in_a_constellation_forms_its_own_region()
    {
        var world = Tranche2();
        Place(world, "force-b", "a6");
        var (orchestrator, _) = Loop(world);

        for (int cycle = 0; cycle < 11; cycle++) orchestrator.Advance(TurnStep.Cycle);

        Assert.Equal("nation-b", world.System("a6").Owner);
        var region = Assert.Single(world.Regions, r => r.Nation == "nation-b" && r.Constellation == "alpha");
        Assert.Equal("a6", region.Capital);
        Assert.Empty(SituationValidator.Validate(world));
    }

    [Fact]
    public void A_foreign_force_suspends_the_countdown_until_it_leaves()
    {
        var world = Tranche2();
        Place(world, "force-a", "a6");
        var (orchestrator, movement) = Loop(world);
        for (int cycle = 0; cycle < 4; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal(7, world.Colonies[0].CyclesLeft);

        Place(world, "force-b", "a6");
        orchestrator.Advance(TurnStep.Shift);
        Assert.Equal(7, world.Colonies[0].CyclesLeft);
        Assert.True(world.System("a6").IsWild);
        Assert.Single(orchestrator.Journal.Events, e => e.Type == "ColonySuspended");
        // La force étrangère porte aussi un vaisseau colonial, mais le système a déjà sa colonie.
        Assert.Equal(1, world.Force("force-b").ColonyShips);

        Assert.True(movement.Order("force-b", "a1", orchestrator.Journal));
        for (int cycle = 0; cycle < 7; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Assert.Single(orchestrator.Journal.Events, e => e.Type == "ColonyResumed");
        Assert.Equal("nation-a", world.System("a6").Owner);
    }

    [Fact]
    public void A_colony_suspended_too_long_is_lost()
    {
        var world = Tranche2();
        Place(world, "force-b", "a6");
        world.Colonies.Add(new Colony { System = "a6", Nation = "nation-a", CyclesLeft = 5 });
        var (orchestrator, _) = Loop(world);

        for (int cycle = 0; cycle < ColonisationSystem.SuspensionLimit - 1; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal(5, Assert.Single(world.Colonies).CyclesLeft);

        Assert.Contains(orchestrator.Advance(TurnStep.Cycle).Interrupts, i => i.Kind == ColonisationSystem.ColonyLost);
        Assert.Single(orchestrator.Journal.Events, e => e.Type == "ColonyAbandoned");
        Assert.DoesNotContain(world.Colonies, c => c.Nation == "nation-a");
        Assert.True(world.System("a6").IsWild);
    }

    [Fact]
    public void A_break_in_the_suspension_restarts_its_count()
    {
        // Le n° 1954 compte des cycles d'affilée : un seul cycle de répit remet le compte à zéro.
        var world = Tranche2();
        world.Force("force-b").ColonyShips = 0;
        world.Colonies.Add(new Colony { System = "a6", Nation = "nation-a", CyclesLeft = 5 });
        var (orchestrator, _) = Loop(world);

        Place(world, "force-b", "a6");
        for (int cycle = 0; cycle < ColonisationSystem.SuspensionLimit - 1; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Place(world, "force-b", "b1");
        orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal(0, world.Colonies[0].SuspendedCycles);

        Place(world, "force-b", "a6");
        for (int cycle = 0; cycle < ColonisationSystem.SuspensionLimit - 1; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal(4, Assert.Single(world.Colonies).CyclesLeft);
    }

    [Fact]
    public void Nothing_is_founded_without_a_colony_ship_or_in_a_held_system()
    {
        var world = Tranche2();
        world.Force("force-a").ColonyShips = 0;
        Place(world, "force-a", "a6");
        Place(world, "force-b", "c1");
        var (orchestrator, _) = Loop(world);

        orchestrator.Advance(TurnStep.Shift);

        Assert.Empty(world.Colonies);
        Assert.True(world.System("a6").IsWild);
        Assert.Equal(1, world.Force("force-b").ColonyShips);
    }

    [Fact]
    public void A_force_sent_to_a_wild_system_colonises_it_on_arrival()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Loop(world);
        int trip = RoutePlanner.Plan(world, "a1", "c6", 1).Sum(leg => leg.Cycles);
        movement.Order("force-a", "c6", orchestrator.Journal);

        for (int cycle = 0; cycle < trip + 10; cycle++) orchestrator.Advance(TurnStep.Cycle);

        Assert.Equal("nation-a", world.System("c6").Owner);
        var founded = orchestrator.Journal.Events.Single(e => e.Type == "ColonyFounded");
        Assert.Equal(trip - 1, founded.Impulse);
    }

    [Fact]
    public void A_colony_survives_a_save()
    {
        var world = Tranche2();
        Place(world, "force-a", "a6");
        var (orchestrator, _) = Loop(world);
        for (int cycle = 0; cycle < 5; cycle++) orchestrator.Advance(TurnStep.Cycle);

        var loaded = SituationLoader.Parse(SituationLoader.Save(world));
        Assert.Equal(6, Assert.Single(loaded.Colonies).CyclesLeft);
        Assert.Equal(SituationLoader.Save(world), SituationLoader.Save(loaded));

        string broken = SituationLoader.Save(world).Replace("\"system\": \"a6\",\n      \"nation\": \"nation-a\"", "\"system\": \"a1\",\n      \"nation\": \"nation-a\"");
        var error = Assert.Throws<CatalogException>(() => SituationLoader.Parse(broken));
        Assert.Contains(error.Errors, e => e.Contains("n'est pas sauvage"));
    }
}
