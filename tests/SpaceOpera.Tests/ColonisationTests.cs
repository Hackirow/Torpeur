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
    public void A_force_with_a_colony_ship_founds_a_colony_that_becomes_a_province_after_a_phase()
    {
        var world = Tranche2();
        Assert.True(world.System("a6").IsWild);
        Place(world, "force-a", "a6");
        var (orchestrator, _) = Loop(world);

        orchestrator.Advance(TurnStep.Cycle);
        var colony = Assert.Single(world.Colonies);
        Assert.Equal(("a6", "nation-a", 40), (colony.System, colony.Nation, colony.CyclesLeft));
        Assert.Equal(0, world.Force("force-a").ColonyShips);

        for (int cycle = 0; cycle < ColonisationSystem.SettlingCycles - 1; cycle++) orchestrator.Advance(TurnStep.Cycle);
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

        for (int cycle = 0; cycle < ColonisationSystem.SettlingCycles + 1; cycle++) orchestrator.Advance(TurnStep.Cycle);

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
        Assert.Equal(37, world.Colonies[0].CyclesLeft);

        Place(world, "force-b", "a6");
        orchestrator.Advance(TurnStep.Shift);
        Assert.Equal(37, world.Colonies[0].CyclesLeft);
        Assert.True(world.System("a6").IsWild);
        Assert.Single(orchestrator.Journal.Events, e => e.Type == "ColonySuspended");
        // La force étrangère porte aussi un vaisseau colonial, mais le système a déjà sa colonie.
        Assert.Equal(1, world.Force("force-b").ColonyShips);

        Assert.True(movement.Order("force-b", "a1", orchestrator.Journal));
        for (int cycle = 0; cycle < 37; cycle++) orchestrator.Advance(TurnStep.Cycle);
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

        for (int cycle = 0; cycle < trip + ColonisationSystem.SettlingCycles; cycle++) orchestrator.Advance(TurnStep.Cycle);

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
        Assert.Equal(36, Assert.Single(loaded.Colonies).CyclesLeft);
        Assert.Equal(SituationLoader.Save(world), SituationLoader.Save(loaded));

        string broken = SituationLoader.Save(world).Replace("\"system\": \"a6\",\n      \"nation\": \"nation-a\"", "\"system\": \"a1\",\n      \"nation\": \"nation-a\"");
        var error = Assert.Throws<CatalogException>(() => SituationLoader.Parse(broken));
        Assert.Contains(error.Errors, e => e.Contains("n'est pas sauvage"));
    }

    /// <summary>Fonde une colonie de A à a6, joue la production et le marché, puis la fait disputer par une force de B.</summary>
    private static (World World, Orchestrator Loop) Contested(ColonyCargo? cargo, int cycles)
    {
        var world = Tranche2();
        var origin = world.Force("force-a");
        world.Forces[world.Forces.IndexOf(origin)] = new Force
        {
            Id = origin.Id, Name = origin.Name, Nation = origin.Nation, Ships = origin.Ships, ColonyShips = 1, ColonyCargo = cargo,
        };
        Place(world, "force-a", "a6");
        var options = new InterruptOptions().Disable(InterruptKind.Arrival).Disable(InterruptKind.Contact).Disable(InterruptKind.Shortage);
        var loop = StrategicLoop.Create(world, TestData.Buildings, TestData.Market, options);
        loop.Advance(TurnStep.Cycle);
        Place(world, "force-b", "a6");
        for (int cycle = 0; cycle < cycles; cycle++) loop.Advance(TurnStep.Cycle);
        return (world, loop);
    }

    [Fact]
    public void A_colony_ship_lands_the_base_and_its_standard_cargo()
    {
        var (world, _) = Contested(null, 0);
        var planet = world.Planet("a6-colony");
        Assert.Equal(500, planet.Inhabitants);
        Assert.Equal(3000, planet.Stock("meal"));
        Assert.Equal(["colony.base", "farm", "cantina.meal"], planet.Buildings.Select(b => b.Kind));
        Assert.Equal([10, 2, 2], planet.Buildings.Select(b => b.Teams));
        Assert.Equal(ColonyCargo.FreeHolds, ColonyCargo.Standard.HoldsUsed);
        Assert.Empty(SituationValidator.Validate(world));
    }

    [Fact]
    public void The_base_makes_and_uses_its_own_energy_and_serves_its_colonists()
    {
        var (world, loop) = Contested(null, 3);
        var planet = world.Planet("a6-colony");
        // 200 énergie par cycle, pour 140 de base et 4 de recette (n° 1942, 1854).
        Assert.Equal(100, planet.Buildings[0].LastSupply);
        int index = world.Planets.IndexOf(planet);
        Assert.Equal([50, 50], loop.Journal.Events.Last(e => e.Type == "Consumed:service" && e.Source == index).Values);
    }

    [Fact]
    public void A_viable_colony_contested_for_twenty_cycles_becomes_an_independent_minor()
    {
        var (world, loop) = Contested(null, ColonisationSystem.SuspensionLimit - 1);
        Assert.Single(world.Colonies);
        loop.Advance(TurnStep.Cycle);

        Assert.Empty(world.Colonies);
        var free = world.Nation("free-a6");
        Assert.Equal((NationKind.Minor, "a6"), (free.Kind, free.Capital));
        Assert.Equal(world.Nation("nation-a").Position, free.Position);
        Assert.Equal("free-a6", world.System("a6").Owner);
        Assert.Contains(loop.Journal.Events, e => e.Type == "ColonyIndependent");
        Assert.Empty(SituationValidator.Validate(world));

        // La nouvelle nation reçoit ses rapports au shift suivant, et survit à une sauvegarde.
        for (int cycle = 0; cycle < 20; cycle++) loop.Advance(TurnStep.Cycle);
        Assert.Equal(4, world.Reports.Count(r => r.Nation == "free-a6"));
        Assert.Equal("free-a6", SituationLoader.Parse(SituationLoader.Save(world)).System("a6").Owner);
    }

    [Fact]
    public void A_colony_short_of_food_is_abandoned_and_its_site_can_be_settled_again()
    {
        var (world, loop) = Contested(new ColonyCargo { Colonists = 500, Reserves = { ["meal"] = 1000 } }, ColonisationSystem.SuspensionLimit - 1);
        // Avec un vaisseau colonial, la force de B s'installerait dès ce cycle : on le lui retire pour voir le site vide.
        world.Force("force-b").ColonyShips = 0;
        loop.Advance(TurnStep.Cycle);
        Assert.Empty(world.Colonies);
        Assert.True(world.System("a6").IsWild);
        Assert.Contains(loop.Journal.Events, e => e.Type == "ColonyAbandoned");
        var planet = world.Planet("a6-colony");
        Assert.Equal(0, planet.Inhabitants);
        Assert.Empty(planet.Buildings);
        // Déserte, elle n'a plus de prix, même après la fin du shift.
        for (int cycle = 0; cycle < 10; cycle++) loop.Advance(TurnStep.Cycle);
        Assert.Empty(planet.Prices);

        world.Force("force-b").ColonyShips = 1;
        loop.Advance(TurnStep.Cycle);
        Assert.Equal("nation-b", Assert.Single(world.Colonies).Nation);
        Assert.Equal(500, world.Planet("a6-colony").Inhabitants);
        Assert.Empty(SituationValidator.Validate(world));
    }

    [Fact]
    public void A_cargo_over_twenty_holds_is_refused()
    {
        var (world, _) = Contested(new ColonyCargo { Colonists = 1501, Buildings = { "farm" } }, 0);
        Assert.Contains(SituationValidator.Validate(world), e => e.Contains("Soutes", StringComparison.Ordinal));
    }

    [Fact]
    public void The_quay_of_the_base_opens_a_province_to_the_market()
    {
        var (world, loop) = Contested(null, 0);
        Place(world, "force-b", "b1");
        // Seule A garde des biens et seule sa colonie en manque : l'échange ne dépend que du quai (n° 1942).
        foreach (var planet in world.Planets.Where(p => p.Id != "a1-prime")) planet.Inhabitants = planet.Id == "a6-colony" ? 500 : 0;
        world.Planet("b1-prime").Buildings.Clear();
        world.Planet("a1-prime").Stocks["goods"] = 200_000;
        world.Planet("a6-colony").Stocks["goods"] = 0;
        for (int cycle = 0; cycle < ColonisationSystem.SettlingCycles + 10; cycle++) loop.Advance(TurnStep.Cycle);

        Assert.Equal("nation-a", world.System("a6").Owner);
        Assert.Contains(loop.Journal.Events, e => e.Type == "TradeShipped:goods" && e.Target == world.Planets.IndexOf(world.Planet("a6-colony")) && e.Values[0] == 500);
    }
}
