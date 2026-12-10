namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Terrain neutre (n° 776-778) : passe de croisement en V, route parallèle, armes de prédilection.</summary>
public class FormationManeuverTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, heading);

    /// <summary>Le scénario de référence, réduit à un vaisseau par camp.</summary>
    private static ScenarioDef OneOnOne(string scenario, string design0, string design1, int range = 0)
    {
        var def = TestData.Catalog.Scenario(scenario);
        var sq0 = def.Squadrons[0] with { Ships = [new ScenarioShip(design0, new Vec2(0, 0), 0)], EngagementRange = range };
        var sq1 = def.Squadrons[1] with { Ships = [new ScenarioShip(design1, new Vec2(400, 0), 180)], EngagementRange = range };
        // Sans point de sortie : ces duels mesurent la géométrie des manœuvres, pas le retrait d'un vaisseau aux
        // soutes vides (n° 765), qui détacherait les deux cuirassés avant leur croisement.
        return def with { Squadrons = [sq0, sq1], ExitPoints = [] };
    }

    [Fact]
    public void Favored_family_sets_the_engagement_range()
    {
        var escort = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var cruiser = Ship(1, "cruiser.ref1", 0, Vec2.Zero);
        var battleship = Ship(2, "battleship.ref1", 0, Vec2.Zero);
        Assert.Equal(WeaponFamily.Ray, SideAi.FavoredFamily(escort));
        Assert.Equal(WeaponFamily.Launcher, SideAi.FavoredFamily(cruiser));
        Assert.Equal(WeaponFamily.Cannon, SideAi.FavoredFamily(battleship));
        Assert.Equal(80, SideAi.EngagementRange(escort), 6);   // rayon 100 × 0,8
        Assert.Equal(160, SideAi.EngagementRange(cruiser), 6); // lanceur 200 × 0,8
        Assert.Equal(64, SideAi.EngagementRange(battleship), 6); // canon lourd 80 × 0,8
        Assert.Equal(200, SideAi.OuterRange(escort), 6);
    }

    [Fact]
    public void Formation_maneuver_comes_from_the_scenario_and_is_kept_by_the_ai()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.passe"), 1);
        Assert.Equal(Maneuver.Pass, replay.Snapshots[0].Squadrons[0].Maneuver);
        foreach (var state in replay.Snapshots)
            foreach (var sq in state.Squadrons.Where(s => !s.Broken))
                Assert.Equal(Maneuver.Pass, sq.Maneuver);
    }

    [Fact]
    public void Pass_crosses_then_keeps_going_away()
    {
        var replay = BattleRunner.Play(TestData.Catalog, OneOnOne("pyramide.passe", "battleship.ref1", "battleship.ref1"), 1);
        int crossed = -1;
        for (int i = 0; i < replay.Snapshots.Count; i++)
        {
            var s = replay.Snapshots[i];
            if (s.Ships.Any(x => x.Status != ShipStatus.Active)) break;
            if (s.Ships[0].Position.X > s.Ships[1].Position.X) { crossed = i; break; }
        }
        Assert.True(crossed > 0, "les deux cuirassés ne se sont pas croisés");
        // Après le croisement, chacun garde sa route et s'éloigne au lieu de faire demi-tour sur place.
        var later = replay.Snapshots[Math.Min(crossed + 5, replay.Snapshots.Count - 1)];
        if (later.Ships.All(x => x.Status == ShipStatus.Active))
        {
            Assert.True(later.Ships[0].Velocity.X > 0);
            Assert.True(later.Ships[1].Velocity.X < 0);
            Assert.True(later.Ships[0].Position.X - later.Ships[1].Position.X > 0);
        }
    }

    [Fact]
    public void Parallel_formations_run_the_same_way()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.parallele"), 1);
        var state = replay.Snapshots[20];
        double Vy(int side) => state.Ships.Where(s => s.Side.Value == side && s.Status == ShipStatus.Active).Average(s => s.Velocity.Y);
        Assert.True(Vy(0) > 0.5 && Vy(1) > 0.5, $"{Vy(0):0.00} / {Vy(1):0.00}");
    }

    [Fact]
    public void Chosen_engagement_range_is_held_in_parallel()
    {
        static double MeanDistance(BattleReplay replay)
        {
            var d = replay.Snapshots.Skip(40).Take(20)
                .Where(s => s.Ships.All(x => x.Status == ShipStatus.Active))
                .Select(s => (s.Ships[0].Position - s.Ships[1].Position).Length).ToList();
            Assert.NotEmpty(d);
            return d.Average();
        }
        // Deux cuirassés : par défaut la distance du canon (64) ; à 150 demandés, ils restent plus loin.
        var near = MeanDistance(BattleRunner.Play(TestData.Catalog, OneOnOne("pyramide.parallele", "battleship.ref1", "battleship.ref1"), 1));
        var far = MeanDistance(BattleRunner.Play(TestData.Catalog, OneOnOne("pyramide.parallele", "battleship.ref1", "battleship.ref1", 150), 1));
        Assert.True(far > near + 40, $"{near:0} contre {far:0}");
    }

    [Fact]
    public void Setting_the_engagement_range_needs_no_command_roll()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var sq = new SquadronState { Id = new SquadronId(0), Side = new SideId(0), Commander = new Commander(), Engaged = true };
        var state = new BattleState { Seed = 1, Ships = [a], Squadrons = [sq] };
        var journal = new BattleJournal();
        new BattleRules().Step(state, [new SetEngagementRange(sq.Id, 120)], journal);
        Assert.Equal(120, sq.EngagementRange);
        Assert.DoesNotContain(journal.Events, e => e.Type == "CommandMove");
        Assert.Single(journal.Events, e => e.Type == "EngagementRangeSet");
    }
}
