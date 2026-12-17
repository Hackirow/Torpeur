namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Désengager contre Poursuivre (n° 642, 651).</summary>
public class PursuitTests
{
    private static (BattleState State, SquadronState Fleeing, SquadronState Pursuer) Setup(ulong seed, Commander fleeing, Commander pursuer, Mission mission = Mission.Pursue)
    {
        var a = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "patrol.ref2", new Vec2(-45, 0), 0);
        var d = ShipBuilder.Create(TestData.Catalog, 1, 1, 1, "escort.ref1", new Vec2(400, 0), Math.PI);
        var f = new SquadronState { Id = new SquadronId(0), Side = new SideId(0), Maneuver = Maneuver.Disengage, Commander = fleeing, Engaged = true };
        var p = new SquadronState { Id = new SquadronId(1), Side = new SideId(1), Mission = mission, TargetTrack = 0, Commander = pursuer, Engaged = true };
        var state = new BattleState
        {
            Seed = seed, Ships = [a, d], Squadrons = [f, p], Defender = new SideId(1), ExitPoints = [new Vec2(-50, 0)],
        };
        return (state, f, p);
    }

    [Fact]
    public void Without_pursuer_the_squadron_leaves_at_once()
    {
        var (state, _, _) = Setup(1, new Commander(), new Commander(), Mission.Defend);
        var journal = new BattleJournal();
        new BattleRules().Step(state, [], journal);
        Assert.Equal(ShipStatus.Escaped, state.Ships[0].Status);
        Assert.DoesNotContain(journal.Events, e => e.Type == "PursuitContest");
    }

    [Fact]
    public void Strong_pursuer_holds_back_a_weak_commander_most_of_the_time()
    {
        int held = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (state, fleeing, _) = Setup(seed, new Commander(0, 0), new Commander(100, 100));
            var journal = new BattleJournal();
            new BattleRules().Step(state, [], journal);
            Assert.Single(journal.Events, e => e.Type == "PursuitContest");
            if (state.Ships[0].Status == ShipStatus.Active)
            {
                held++;
                Assert.Equal(state.Impulse + Pursuit.RetryImpulses, fleeing.NextContestImpulse);
            }
        }
        Assert.True(held >= 16, $"{held} sur 20");
    }

    [Fact]
    public void Weak_pursuer_lets_a_strong_commander_go_and_escape_stays_granted()
    {
        int escaped = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (state, fleeing, _) = Setup(seed, new Commander(100, 100), new Commander(0, 0));
            new BattleRules().Step(state, [], new BattleJournal());
            if (state.Ships[0].Status == ShipStatus.Escaped) { escaped++; Assert.True(fleeing.EscapeGranted); }
        }
        Assert.True(escaped >= 16, $"{escaped} sur 20");
    }

    [Fact]
    public void Held_squadron_cannot_retry_before_three_impulses()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (state, fleeing, _) = Setup(seed, new Commander(0, 0), new Commander(100, 100));
            var journal = new BattleJournal();
            new BattleRules().Step(state, [], journal);
            if (state.Ships[0].Status != ShipStatus.Active) continue;
            state.Ships[0].Velocity = Vec2.Zero;
            state.Ships[0].Position = new Vec2(-50, 0);
            new BattleRules().Step(state, [], journal);
            new BattleRules().Step(state, [], journal);
            Assert.Single(journal.Events, e => e.Type == "PursuitContest");
            Assert.Equal(ShipStatus.Active, state.Ships[0].Status);
            return;
        }
        Assert.Fail("Aucune graine où la poursuite retient l'escadre");
    }

    [Fact]
    public void Pursuit_scenario_loads()
    {
        var sc = TestData.Catalog.Scenario("poursuite.rupture");
        Assert.Equal(Mission.Pursue, sc.Squadrons[1].Mission);
    }
}
