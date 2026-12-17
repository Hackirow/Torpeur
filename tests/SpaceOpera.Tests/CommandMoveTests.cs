namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;
using SpaceOpera.Data;

/// <summary>« Commander l'escadre » et « Émerger » (n° 641 à 651).</summary>
public class CommandMoveTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, int squadron = -1)
        => ShipBuilder.Create(TestData.Catalog, id, side, squadron < 0 ? side : squadron, design, pos, 0);

    private static SquadronState Squadron(int side, Commander? commander = null) =>
        new() { Id = new SquadronId(side), Side = new SideId(side), Commander = commander ?? new Commander() };

    [Fact]
    public void Default_commander_rolls_at_fifty_percent_against_100()
    {
        var sq = Squadron(0);
        var state = new BattleState { Seed = 1, Ships = [Ship(0, "escort.ref1", 0, Vec2.Zero)], Squadrons = [sq] };
        Assert.Equal(100, SquadronCommand.Difficulty(state, sq));
        var check = new MoveCheck(SquadronCommand.MoveId, sq.Commander.Charisma, sq.Commander.Squadron, 100, []);
        Assert.Equal(50, check.Target);
    }

    [Fact]
    public void Difficulty_rises_by_10_per_band_of_4_points_beyond_the_commander_capacity()
    {
        var ships = Enumerable.Range(0, 10).Select(i => Ship(i, "patrol.ref2", 0, new Vec2(0, 10 * i))).ToList();
        var sq = Squadron(0);
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq] };
        // 10 patrouilleurs à 4 points, délégués à 2 (n° 147, 153) : 20 points ; commodore 16 (n° 714) → 1 tranche.
        Assert.Equal(20, FormationCommand.Load(state, sq));
        Assert.Equal(110, SquadronCommand.Difficulty(state, sq));
        Assert.Equal(5, FormationCommand.OverflowPercent(state, sq));
        // Flottille : capitaine de vaisseau, 8 points ; 12 de trop = 3 tranches.
        sq.Echelon = NavalEchelon.Flottille;
        Assert.Equal(130, SquadronCommand.Difficulty(state, sq));
        Assert.Equal(15, FormationCommand.OverflowPercent(state, sq));
        Squadrons.PushDoctrine(state, ships);
        Assert.Equal(15, SquadronCommand.PenaltyPercent(state, ships[0]));
    }

    [Fact]
    public void Overflow_penalty_is_capped_at_35_percent()
    {
        var ships = Enumerable.Range(0, 40).Select(i => Ship(i, "patrol.ref2", 0, new Vec2(0, 10 * i))).ToList();
        var sq = Squadron(0);
        sq.Echelon = NavalEchelon.Aile;
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq] };
        Assert.Equal(35, FormationCommand.OverflowPercent(state, sq));
    }

    [Fact]
    public void Command_costs_follow_the_hull()
    {
        var catalog = TestData.Catalog;
        Assert.Equal(4, Ranks.CommandCost(catalog.Designs["patrol.ref2"]));
        Assert.Equal(4, Ranks.CommandCost(catalog.Designs["escort.ref1"]));
        Assert.Equal(8, Ranks.CommandCost(catalog.Designs["cruiser.ref1"]));
        Assert.Equal(16, Ranks.CommandCost(catalog.Designs["battleship.ref1"]));
        Assert.Equal(16, Ranks.CommandCost(catalog.Designs["carrier.ref1"]));
        Assert.Equal(4, Ranks.CommandCost(catalog.Designs["bastion.ref1"]));
        Assert.Equal(16, Ranks.CommandCost(catalog.Designs["citadelle.ref1"]));
    }

    [Fact]
    public void Context_counts_losses_since_last_roll_and_shaken_state()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 0, new Vec2(0, 10));
        var sq = Squadron(0);
        var state = new BattleState { Seed = 1, Ships = [a, b], Squadrons = [sq] };
        b.Status = ShipStatus.Destroyed;
        sq.CohesionCost = 60;
        var context = SquadronCommand.Context(state, sq, engagement: false);
        Assert.Contains(context, m => m.Source == "losses" && m.Value == -10);
        Assert.Contains(context, m => m.Source == "shaken" && m.Value == -10);
        sq.LostAtLastRoll = 1;
        Assert.DoesNotContain(SquadronCommand.Context(state, sq, false), m => m.Source == "losses");
    }

    [Fact]
    public void Order_change_rolls_once_per_impulse_and_is_journaled()
    {
        var sq = Squadron(0);
        var state = new BattleState { Seed = 3, Ships = [Ship(0, "escort.ref1", 0, Vec2.Zero)], Squadrons = [sq] };
        var journal = new BattleJournal();
        new BattleRules().Step(state, [new SetManeuver(sq.Id, Maneuver.Open, null), new SetPosture(sq.Id, Posture.Aggressive)], journal);
        Assert.Single(journal.Events, e => e.Type == "CommandMove");
        // Même ordre a l'impulse suivante : pas de nouveau jet.
        int before = journal.Events.Count(e => e.Type == "CommandMove");
        if (sq.Maneuver == Maneuver.Open)
        {
            new BattleRules().Step(state, [new SetManeuver(sq.Id, Maneuver.Open, null)], journal);
            Assert.Equal(before, journal.Events.Count(e => e.Type == "CommandMove"));
        }
    }

    [Fact]
    public void Failure_delays_the_order_by_one_impulse_without_a_new_roll()
    {
        // Charisme et compétence à 0 : seuil 0, seul un critique 01-05 réussit ; on cherche une graine d'échec.
        for (ulong seed = 1; seed < 50; seed++)
        {
            var sq = Squadron(0, new Commander(0, 0));
            var state = new BattleState { Seed = seed, Ships = [Ship(0, "escort.ref1", 0, Vec2.Zero)], Squadrons = [sq] };
            var journal = new BattleJournal();
            new BattleRules().Step(state, [new SetManeuver(sq.Id, Maneuver.Open, null)], journal);
            if (!journal.Events.Any(e => e.Type == "OrderDelayed")) continue;
            Assert.Equal(Maneuver.Close, sq.Maneuver);
            new BattleRules().Step(state, [], journal);
            Assert.Equal(Maneuver.Open, sq.Maneuver);
            Assert.Single(journal.Events, e => e.Type == "CommandMove");
            return;
        }
        Assert.Fail("Aucun échec trouvé");
    }

    [Fact]
    public void Compromise_costs_depend_on_temperament()
    {
        bool prudentSeen = false, boldSeen = false;
        for (ulong seed = 1; seed < 200 && !(prudentSeen && boldSeen); seed++)
            foreach (var temperament in new[] { Temperament.Prudent, Temperament.Bold })
            {
                var sq = Squadron(0, new Commander(Temperament: temperament));
                var state = new BattleState { Seed = seed, Ships = [Ship(0, "escort.ref1", 0, Vec2.Zero)], Squadrons = [sq] };
                new BattleRules().Step(state, [new SetManeuver(sq.Id, Maneuver.Open, null)], new BattleJournal());
                if (sq.LastOutcome != MoveOutcome.Compromise) continue;
                if (temperament == Temperament.Prudent)
                {
                    Assert.Equal(1, sq.InitiativeLostImpulse);
                    Assert.Equal(0, sq.CohesionCost);
                    prudentSeen = true;
                }
                else
                {
                    Assert.Equal(-1, sq.InitiativeLostImpulse);
                    Assert.Equal(SquadronCommand.BoldCohesionCost, sq.CohesionCost);
                    boldSeen = true;
                }
            }
        Assert.True(prudentSeen && boldSeen);
    }

    [Fact]
    public void Lost_initiative_adds_10_points_to_the_ship_penalty()
    {
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var sq = Squadron(0);
        var state = new BattleState { Seed = 1, Ships = [ship], Squadrons = [sq], Impulse = 4 };
        Assert.Equal(0, SquadronCommand.PenaltyPercent(state, ship));
        sq.InitiativeLostImpulse = 4;
        Assert.Equal(10, SquadronCommand.PenaltyPercent(state, ship));
    }

    [Fact]
    public void Cohesion_under_25_forces_withdrawal()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var sq = Squadron(0);
        sq.RiskAcceptedPercent = 100;
        sq.CohesionCost = 80;
        var state = new BattleState { Seed = 1, Ships = [a], Squadrons = [sq] };
        var journal = new BattleJournal();
        new BattleRules().Step(state, [], journal);
        Assert.True(sq.Broken);
        Assert.Equal(Maneuver.Disengage, sq.Maneuver);
        Assert.Contains(journal.Events, e => e.Type == "SquadronBroken");
    }

    [Fact]
    public void Flagship_loss_triggers_a_succession_roll()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 0, new Vec2(0, 10));
        var sq = Squadron(0);
        sq.RiskAcceptedPercent = 100;
        var state = new BattleState { Seed = 1, Ships = [a, b], Squadrons = [sq] };
        var journal = new BattleJournal();
        new BattleRules().Step(state, [], journal);
        Assert.Equal(a.Id, sq.Flagship);
        a.Status = ShipStatus.Destroyed;
        new BattleRules().Step(state, [], journal);
        Assert.Equal(b.Id, sq.Flagship);
        Assert.Contains(journal.Events, e => e.Type == "CommandMove" && e.Values[^1] == 3);
    }

    [Fact]
    public void Emerge_shifts_the_squadron_on_compromise_or_failure_only()
    {
        var sc = TestData.Catalog.Scenario(DemoBattle.ScenarioId);
        var outcomes = new HashSet<MoveOutcome>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var state = ScenarioBuilder.Build(TestData.Catalog, sc, seed);
            var start = state.Ships.Where(s => s.Side.Value == 0).Select(s => s.Position).ToList();
            var journal = new BattleJournal();
            new BattleRules().Step(state, [], journal);
            var e = journal.Events.Single(x => x.Type == "Emerged");
            var outcome = (MoveOutcome)(int)e.Values[2];
            outcomes.Add(outcome);
            double shift = new Vec2(e.Values[4], e.Values[5]).Length;
            double expected = outcome switch { MoveOutcome.Success => 0, MoveOutcome.Compromise => 30, _ => 60 };
            Assert.Equal(expected, shift, 6);
            Assert.True(state.EmergenceResolved);
        }
        Assert.Equal(3, outcomes.Count);
    }

    [Fact]
    public void Scenario_commanders_load_with_temperament()
    {
        var sq = TestData.Catalog.Scenario(DemoBattle.ScenarioId).Squadrons;
        Assert.Equal(Temperament.Bold, sq[0].Commander!.Temperament);
        Assert.Equal(Temperament.Prudent, sq[1].Commander!.Temperament);
        Assert.Equal(50, sq[1].Commander!.Charisma);
    }
}
