namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Data;

/// <summary>Une escadre est un pion (n° 1362, 1385) : un hexagone, un vecteur et une face communs.</summary>
public class PawnTests
{
    [Fact]
    public void A_squadron_starts_in_one_hex_and_keeps_a_shared_vector()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("duel.patrouille-escorte") with { ImpulseLimit = 20 }, 1);
        // Une émersion ratée disperse l'escadre (move d'émersion) : on ne suit que les escadres restées groupées.
        var scattered = replay.Journal.Events.Where(e => e.Type == "Emerged" && e.Values[2] == (double)Core.Moves.MoveOutcome.Failure)
            .Select(e => ((int)e.Target, e.Source)).ToHashSet();
        foreach (var state in replay.Snapshots)
            foreach (var group in state.Ships.Where(s => s.Status == ShipStatus.Active && !s.Detached
                         && !scattered.Contains((s.Side.Value, s.Squadron.Value))).GroupBy(s => (s.Side, s.Squadron)))
            {
                Assert.Single(group.Select(s => s.Hex).Distinct());
                Assert.Single(group.Select(s => s.Speed).Distinct());
                Assert.Single(group.Select(s => s.Facing).Distinct());
            }
    }

    [Fact]
    public void Every_ship_of_the_pawn_gets_the_lead_heading_at_the_slowest_acceleration()
    {
        var fast = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "escort.ref1", Vec2.Zero, 0);
        var slow = ShipBuilder.Create(TestData.Catalog, 1, 0, 0, "battleship.ref1", Vec2.Zero, 0);
        foreach (var s in new[] { fast, slow }) s.Thrust = SideAi.MaxAcceleration(s) * s.Mass;
        var commands = new List<ICommand> { new SetThrust(fast.Id, 1, 0.5), new SetThrust(slow.Id, 0.2, 2.0) };
        SideAi.MoveAsOnePawn(commands, 0, [fast, slow]);
        var orders = commands.OfType<SetThrust>().ToDictionary(t => t.Target);
        Assert.All(orders.Values, o => Assert.Equal(0.5, o.Heading));
        double Accel(ShipState s) => s.Thrust * orders[s.Id].Throttle / s.Mass;
        Assert.Equal(Math.Round(Accel(slow) * 100), Math.Round(Accel(fast) * 100));
        Assert.True(Accel(fast) <= slow.Thrust / slow.Mass + 1e-9);
    }
}
