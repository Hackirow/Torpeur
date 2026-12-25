namespace SpaceOpera.Tests;

using SpaceOpera.Core.Movement;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Déplacements par plongée et par tunnel (n° 179, 1397, 1399, 1818, 1830).</summary>
public class MovementTests
{
    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    private static (Orchestrator Orchestrator, MovementSystem Movement) Game(World world)
    {
        var movement = new MovementSystem(world);
        return (new Orchestrator(world, [movement], SceneRoutes.Empty, []), movement);
    }

    [Fact]
    public void Within_a_constellation_a_force_dives_straight_to_its_target()
    {
        var world = Tranche2();
        var legs = RoutePlanner.Plan(world, "a1", "a3", diveSpeed: 1);
        var leg = Assert.Single(legs);
        Assert.Equal(new Leg(LegKind.DiveToSystem, "a3", 4), leg);
        Assert.Equal(2, Assert.Single(RoutePlanner.Plan(world, "a1", "a3", diveSpeed: 2)).Cycles);
    }

    [Fact]
    public void Between_constellations_a_force_dives_to_the_mouth_jumps_then_dives_again()
    {
        var world = Tranche2();
        var legs = RoutePlanner.Plan(world, "a1", "b1", diveSpeed: 1);
        Assert.Equal(
            [LegKind.DiveToMouth, LegKind.Jump, LegKind.DiveToMouth, LegKind.Jump, LegKind.DiveToSystem],
            legs.Select(l => l.Kind));
        Assert.Equal(["tunnel-alpha-centre", "tunnel-alpha-centre", "tunnel-centre-beta", "tunnel-centre-beta", "b1"],
            legs.Select(l => l.Target));
    }

    [Fact]
    public void A_jump_lasts_the_same_for_every_force_and_the_dive_is_three_times_slower()
    {
        var world = Tranche2();
        var tunnel = world.Tunnel("tunnel-alpha-centre");
        Assert.Equal(6, tunnel.Line);
        Assert.Equal(4, tunnel.JumpCycles);
        int slow = RoutePlanner.Plan(world, "a1", "c1", 1).Single(l => l.Kind == LegKind.Jump).Cycles;
        int fast = RoutePlanner.Plan(world, "a1", "c1", 3).Single(l => l.Kind == LegKind.Jump).Cycles;
        Assert.Equal(slow, fast);
        // Sur 6 hexagones, le tunnel met 2 cycles de transit, la plongée de départ 6 cycles.
        Assert.Equal(3 * 2, RoutePlanner.DiveCycles(new(0, 0), new(6, 0), diveSpeed: 1));
    }

    [Fact]
    public void A_force_arrives_after_the_cycles_of_its_route_and_raises_an_arrival()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        Assert.True(movement.Order("force-a", "a2", orchestrator.Journal));
        Assert.Null(world.Force("force-a").Location);

        var report = orchestrator.Advance(TurnStep.Shift);

        Assert.Equal(2, report.CyclesPlayed);
        Assert.Equal("a2", world.Force("force-a").Location);
        var arrival = Assert.Single(report.Interrupts);
        Assert.Equal((InterruptKind.Arrival, "a2"), (arrival.Kind, arrival.Place));
        Assert.Contains(orchestrator.Journal.Events, e => e.Type == "ForceDeparted");
        Assert.Contains(orchestrator.Journal.Events, e => e.Type == "ForceArrived");
    }

    [Fact]
    public void A_force_underway_cannot_be_redirected()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        Assert.True(movement.Order("force-a", "a3", orchestrator.Journal));
        orchestrator.Advance(TurnStep.Cycle);
        Assert.False(movement.Order("force-a", "a2", orchestrator.Journal));
        Assert.Equal("a3", world.Force("force-a").Route[^1].Target);
    }

    [Fact]
    public void Two_nations_meeting_in_a_system_raise_one_contact_per_force_there()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        movement.Order("force-a", "c6", orchestrator.Journal);
        movement.Order("force-b", "c6", orchestrator.Journal);
        var options = new InterruptOptions().Disable(InterruptKind.Arrival);
        orchestrator = new Orchestrator(world, [movement], SceneRoutes.Empty, [], options);

        var contacts = new List<Interrupt>();
        while (contacts.Count == 0 && world.Cycle < 100)
            contacts.AddRange(orchestrator.Advance(TurnStep.Shift).Interrupts.Where(i => i.Kind == InterruptKind.Contact));

        Assert.Equal(2, contacts.Count);
        Assert.All(contacts, c => Assert.Equal("c6", c.Place));
        Assert.Equal(["force-a", "force-b"], world.ForcesIn("c6").Select(f => f.Id));
    }

    [Fact]
    public void A_game_saved_underway_resumes_and_arrives_at_the_same_cycle()
    {
        var straight = Tranche2();
        var (first, movement) = Game(straight);
        movement.Order("force-a", "b1", first.Journal);
        first.Advance(TurnStep.Cycle);
        first.Advance(TurnStep.Cycle);
        first.Advance(TurnStep.Cycle);

        var resumed = SituationLoader.Parse(SituationLoader.Save(straight));
        var (second, _) = Game(resumed);
        while (first.Advance(TurnStep.Shift).Interrupts.Count == 0) { }
        while (second.Advance(TurnStep.Shift).Interrupts.Count == 0) { }

        Assert.Equal("b1", resumed.Force("force-a").Location);
        Assert.Equal(straight.Cycle, resumed.Cycle);
    }

    [Fact]
    public void A_planned_departure_leaves_on_its_cycle()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        Assert.True(movement.Order("force-a", "a3", orchestrator.Journal, departAt: 2));
        // Redonner le même ordre ne change rien, et n'écrit rien de plus.
        Assert.True(movement.Order("force-a", "a3", orchestrator.Journal, departAt: 2));
        Assert.Single(orchestrator.Journal.Events, e => e.Type == "DeparturePlanned");

        orchestrator.Advance(TurnStep.Cycle);
        orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal("a1", world.Force("force-a").Location);

        orchestrator.Advance(TurnStep.Cycle);
        Assert.True(world.Force("force-a").IsUnderway);
        Assert.Null(world.Force("force-a").Planned);
        Assert.Equal(2, orchestrator.Journal.Events.Single(e => e.Type == "ForceDeparted").Impulse);
    }

    [Fact]
    public void Forces_with_planned_departures_arrive_together()
    {
        // La force de B est plus loin de c6 que celle de A : A attend l'écart entre les deux trajets (n° 1928).
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        int CyclesTo(string force) => RoutePlanner.Plan(world, world.Force(force).Location!, "c6", 1).Sum(l => l.Cycles);
        int a = CyclesTo("force-a"), b = CyclesTo("force-b");
        Assert.NotEqual(a, b);
        long meeting = Math.Max(a, b);
        movement.Order("force-a", "c6", orchestrator.Journal, departAt: meeting - a);
        movement.Order("force-b", "c6", orchestrator.Journal, departAt: meeting - b);

        while (world.Cycle < meeting) orchestrator.Advance(TurnStep.Cycle);

        Assert.Equal(["force-a", "force-b"], world.ForcesIn("c6").Select(f => f.Id));
        Assert.Single(world.ForcesIn("c6").Select(f => f.ArrivedAt).Distinct());
    }

    [Fact]
    public void A_planned_departure_can_be_replaced_or_cancelled()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        movement.Order("force-a", "a3", orchestrator.Journal, departAt: 5);
        // Tant que la force n'est pas partie, un nouvel ordre remplace le premier.
        movement.Order("force-a", "a2", orchestrator.Journal, departAt: 3);
        Assert.Equal(new PlannedMove("a2", 3), world.Force("force-a").Planned);

        StrategicLoop.CancelMove(orchestrator, "force-a");
        StrategicLoop.CancelMove(orchestrator, "force-a"); // plus rien à annuler : sans effet
        for (int cycle = 0; cycle < 6; cycle++) orchestrator.Advance(TurnStep.Cycle);
        Assert.Equal("a1", world.Force("force-a").Location);
        Assert.Single(orchestrator.Journal.Events, e => e.Type == "DepartureCancelled");
    }

    [Fact]
    public void A_planned_departure_is_saved_and_its_destination_checked()
    {
        var world = Tranche2();
        var (orchestrator, movement) = Game(world);
        movement.Order("force-a", "a3", orchestrator.Journal, departAt: 4);
        string saved = SituationLoader.Save(world);
        Assert.Equal(new PlannedMove("a3", 4), SituationLoader.Parse(saved).Force("force-a").Planned);

        world.Force("force-a").Planned = new PlannedMove("nowhere", 4);
        Assert.Contains(SituationValidator.Validate(world), e => e.Contains("départ prévu"));
    }
}
