namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Batailles à plusieurs camps : postures, coalitions, défenseur, fin, issue par camp et zones (n° 1826 à 1829, 1832, 1833).</summary>
public class MultiSideBattleTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, heading);

    private static readonly SideId S0 = new(0), S1 = new(1), S2 = new(2);

    private static (BattleOutcome? Outcome, BattleJournal Journal) Run(BattleState state, int impulses)
    {
        var rules = new BattleRules();
        var journal = new BattleJournal();
        for (int i = 0; i < impulses; i++)
            if (rules.Step(state, [], journal) is { } outcome) return (outcome, journal);
        return (null, journal);
    }

    [Fact]
    public void Undeclared_pairs_are_enemies()
    {
        var r = new SideRelations();
        Assert.True(r.IsDefault);
        Assert.Equal(SidePosture.Enemy, r.PostureOf(S0, S1));
        Assert.True(r.MayFire(S0, S1));
        Assert.Equal(SidePosture.Ally, r.PostureOf(S1, S1));
        Assert.Equal(EngagementRule.ReturnFire, r.RuleOf(S0));
    }

    [Fact]
    public void Coalitions_join_allies_step_by_step()
    {
        var r = new SideRelations();
        r.Set(S1, S2, SidePosture.Ally);
        r.Set(S2, new SideId(3), SidePosture.Ally);
        Assert.Equal(S1, r.CoalitionOf(new SideId(3)));
        Assert.Equal(S0, r.CoalitionOf(S0));
        Assert.False(r.MayFire(S1, S2));
        r.Set(S0, S1, SidePosture.Neutral);
        Assert.False(r.MayFire(S0, S1));
        r.SetRule(S0, EngagementRule.Free);
        Assert.True(r.MayFire(S0, S1));
    }

    [Fact]
    public void Allies_share_contacts_and_never_fire_at_each_other()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(10, 0));
        var e = Ship(2, "escort.ref1", 2, new Vec2(30, 0), Math.PI);
        var state = new BattleState { Seed = 3, Ships = [a, b, e], MaxImpulses = 40 };
        state.Relations.Set(S0, S1, SidePosture.Ally);
        var (_, journal) = Run(state, 40);

        Assert.Same(state.ContactsOf(S0), state.ContactsOf(S1));
        Assert.Null(state.ContactsOf(S0).Find(b.Id.Value));
        Assert.NotNull(state.ContactsOf(S0).Find(e.Id.Value));
        Assert.DoesNotContain(journal.Events, x => x.Type is "Hit" or "Miss" && x.Source == a.Id.Value && x.Target == b.Id.Value);
        Assert.DoesNotContain(journal.Events, x => x.Type is "Hit" or "Miss" && x.Source == b.Id.Value && x.Target == a.Id.Value);
        Assert.Contains(journal.Events, x => x.Type is "Hit" or "Miss" && x.Target == e.Id.Value);
    }

    [Fact]
    public void Neutrals_that_hold_fire_end_the_battle_at_once()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(20, 0), Math.PI);
        var state = new BattleState { Seed = 1, Ships = [a, b] };
        state.Relations.Set(S0, S1, SidePosture.Neutral);
        var (outcome, journal) = Run(state, 5);
        Assert.Equal("NoEnemyInLine", outcome!.Reason);
        Assert.DoesNotContain(journal.Events, x => x.Type is "Hit" or "Miss");
    }

    [Fact]
    public void Fire_on_a_neutral_turns_it_enemy_with_an_incident()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(20, 0), Math.PI);
        // Un troisième camp ennemi lointain entretient la bataille tant que la paire neutre ne tire pas.
        var far = Ship(2, "escort.ref1", 2, new Vec2(1_000_000, 0));
        var state = new BattleState { Seed = 1, Ships = [a, b, far], MaxImpulses = 30 };
        state.Relations.Set(S0, S1, SidePosture.Neutral);
        state.Relations.SetRule(S0, EngagementRule.Free);
        var (_, journal) = Run(state, 30);

        var incident = Assert.Single(journal.Events, x => x.Type == "Incident");
        Assert.Equal(0, incident.Source);
        Assert.Equal(1, incident.Target);
        Assert.NotNull(incident.Cause);
        Assert.Equal(SidePosture.Enemy, state.Relations.PostureOf(S0, S1));
        // Devenu ennemi, le camp 1 riposte.
        Assert.Contains(journal.Events, x => x.Type is "Hit" or "Miss" && x.Source == b.Id.Value && x.Target == a.Id.Value);
    }

    [Theory]
    [InlineData(20, true)]          // à portée : le premier tir fait de la neutre une ennemie, avec un incident
    [InlineData(1_000_000, false)]  // hors de portée : personne ne tire, mais la menace tient la bataille ouverte
    public void Free_fire_on_a_neutral_keeps_the_battle_open(int distance, bool fires)
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(distance, 0), Math.PI);
        var state = new BattleState { Seed = 1, Ships = [a, b], MaxImpulses = 30 };
        state.Relations.Set(S0, S1, SidePosture.Neutral);
        state.Relations.SetRule(S0, EngagementRule.Free);

        var (outcome, journal) = Run(state, 5);
        Assert.Null(outcome);
        Assert.Equal(fires ? 1 : 0, journal.Events.Count(x => x.Type == "Incident" && x.Source == 0 && x.Target == 1));
        Assert.Equal(fires ? SidePosture.Enemy : SidePosture.Neutral, state.Relations.PostureOf(S0, S1));
    }

    [Fact]
    public void A_side_without_enemy_in_line_ends_its_engagement_while_others_fight()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(1_000_000, 0));
        var n = Ship(2, "escort.ref1", 2, new Vec2(0, 1_000_000));
        var state = new BattleState { Seed = 1, Ships = [a, b, n], MaxImpulses = 10 };
        state.Relations.Set(S0, S2, SidePosture.Neutral);
        state.Relations.Set(S1, S2, SidePosture.Neutral);
        var (outcome, journal) = Run(state, 10);

        var ended = Assert.Single(journal.Events, x => x.Type == "EngagementEnded");
        Assert.Equal(2, ended.Source);
        Assert.NotNull(outcome);
        Assert.Contains(outcome.Reason, new[] { "ImpulseLimit", "Stalemate" });
        Assert.Null(outcome.Winner);
        Assert.Equal(3, outcome.Sides.Count);
    }

    [Fact]
    public void Defender_allies_defend_and_see_every_emergence()
    {
        var d = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var ally = Ship(1, "escort.ref1", 1, new Vec2(5, 0));
        var x = Ship(2, "escort.ref1", 2, new Vec2(500, 0));
        var y = Ship(3, "escort.ref1", 3, new Vec2(-500, 0));
        var state = new BattleState
        {
            Seed = 1, Ships = [d, ally, x, y], Defender = S0,
            Emergences = [new EmergenceZone(x.Position, 10, S2, x.Mass), new EmergenceZone(y.Position, 10, new SideId(3), y.Mass)],
        };
        state.Relations.Set(S0, S1, SidePosture.Ally);
        Assert.True(state.IsDefending(S1));
        Assert.False(state.IsDefending(S2));
        Assert.Equal(2, SideView.Of(state, S1).Emergences.Count);
        Assert.Equal(S2, Assert.Single(SideView.Of(state, S2).Emergences).Side);
    }

    [Fact]
    public void Each_side_judges_its_tactical_result()
    {
        Assert.Equal(TacticalResult.None, SideResult.Judge(0, 0));
        Assert.Equal(TacticalResult.None, SideResult.Judge(2, 2));
        Assert.Equal(TacticalResult.Minor, SideResult.Judge(3, 2));
        // Seuil mineur à 1,25 (n° 1832, réglage de TEST) : 5 contre 4 l'atteint, 6 contre 5 non.
        Assert.Equal(TacticalResult.Minor, SideResult.Judge(5, 4));
        Assert.Equal(TacticalResult.None, SideResult.Judge(6, 5));
        Assert.Equal(TacticalResult.Major, SideResult.Judge(4, 2));
        Assert.Equal(TacticalResult.Major, SideResult.Judge(5, 0));
    }

    [Fact]
    public void Losses_are_booked_per_pair_and_reported_per_side()
    {
        var a = Ship(0, "cruiser.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(30, 0), Math.PI);
        var state = new BattleState { Seed = 5, Ships = [a, b], MaxImpulses = 400 };
        var (outcome, journal) = Run(state, 400);
        Assert.NotNull(outcome);
        int byA = state.Losses.GetValueOrDefault((1, 0));
        Assert.Equal(b.LostPoints, byA);
        var resultA = outcome.Of(S0)!;
        Assert.Equal(byA, resultA.Inflicted);
        Assert.Equal(state.Losses.GetValueOrDefault((0, 1)), resultA.Suffered);
        Assert.Equal(2, journal.Events.Count(x => x.Type == "SideOutcome"));
    }

    [Fact]
    public void Battle_zones_merge_step_by_step_and_fight_only_with_an_enemy_pair()
    {
        var relations = new SideRelations();
        relations.Set(S0, S1, SidePosture.Ally);
        var forces = new List<ZoneForce>
        {
            new(1, S0, new Hex(0, 0)),
            new(2, S1, new Hex(3, 0)),
            new(3, S2, new Hex(6, 0)),
            new(4, S2, new Hex(20, 0)),
        };
        var groups = BattleZones.Group(forces, relations);
        Assert.Equal([1, 2, 3], groups[0].Forces);
        Assert.True(groups[0].Fights);
        Assert.Equal([4], groups[1].Forces);
        Assert.False(groups[1].Fights);

        // Deux alliés au contact ne livrent pas bataille.
        Assert.False(BattleZones.Group([forces[0], forces[1]], relations).Single().Fights);
    }

    [Fact]
    public void Zone_diameter_follows_mission_within_detection()
    {
        Assert.Equal(3, BattleZones.DiameterOf(new ZoneForce(1, S0, new Hex(0, 0))));
        Assert.Equal(9, BattleZones.DiameterOf(new ZoneForce(1, S0, new Hex(0, 0), 9, 9)));
        Assert.Equal(5, BattleZones.DiameterOf(new ZoneForce(1, S0, new Hex(0, 0), 9, 6)));
        Assert.Equal(3, BattleZones.DiameterOf(new ZoneForce(1, S0, new Hex(0, 0), 9, 1)));
        // Rayons 4 et 1 : les zones se touchent jusqu'à 6 cases.
        var wide = new ZoneForce(1, S0, new Hex(0, 0), 9, 9);
        Assert.True(BattleZones.Touch(wide, new ZoneForce(2, S2, new Hex(6, 0))));
        Assert.False(BattleZones.Touch(wide, new ZoneForce(2, S2, new Hex(7, 0))));
    }

    [Fact]
    public void Scenario_reads_postures_rules_and_several_emergences()
    {
        const string json = """
            {"scenarios": [{"id": "trois", "map": {}, "defender": 0,
              "emergence": [{"side": 1, "center": [100, 0], "radius": 10}, {"side": 2, "center": [-100, 0], "radius": 10}],
              "postures": [{"sides": [1, 2], "posture": "Neutral"}],
              "engagement": [{"side": 2, "rule": "Free"}],
              "squadrons": [
                {"id": 0, "side": 0, "mission": "Defend", "ships": [{"design": "escort.ref1", "position": [0, 0]}]},
                {"id": 1, "side": 1, "mission": "Defend", "ships": [{"design": "escort.ref1", "position": [100, 0]}]},
                {"id": 2, "side": 2, "mission": "Defend", "ships": [{"design": "escort.ref1", "position": [-100, 0]}]}]}]}
            """;
        var scenario = CatalogLoader.LoadScenarios(json)["trois"];
        Assert.Empty(ScenarioBuilder.Validate(scenario, TestData.Catalog));
        var state = ScenarioBuilder.Build(TestData.Catalog, scenario, 1);
        Assert.Equal(2, state.Emergences.Count);
        Assert.Equal(SidePosture.Neutral, state.Relations.PostureOf(S2, S1));
        Assert.True(state.Relations.MayFire(S2, S1));
        Assert.False(state.Relations.MayFire(S1, S2));
    }

    [Fact]
    public void Allies_see_the_contacts_of_their_coalition()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(10, 0));
        var e = Ship(2, "escort.ref1", 2, new Vec2(40, 0), Math.PI);
        var state = new BattleState { Seed = 3, Ships = [a, b, e], MaxImpulses = 3 };
        state.Relations.Set(S0, S1, SidePosture.Ally);
        var (_, journal) = Run(state, 3);
        var disclosure = Disclosure.Of([state]);
        var contact = journal.Events.First(x => x.Type == "ContactLevel");
        Assert.True(disclosure.KnownTo(contact, S1));
        Assert.False(disclosure.KnownTo(contact, S2));
    }

    [Fact]
    public void Side_view_tells_which_tracks_may_be_engaged()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var n = Ship(1, "escort.ref1", 1, new Vec2(20, 0), Math.PI);
        var e = Ship(2, "escort.ref1", 2, new Vec2(0, 20));
        var state = new BattleState { Seed = 1, Ships = [a, n, e], MaxImpulses = 2 };
        state.Relations.Set(S0, S1, SidePosture.Neutral);
        Run(state, 1);
        var view = SideView.Of(state, S0);
        Assert.NotNull(view.Contacts.Find(n.Id.Value));
        Assert.False(view.MayEngage(n.Id.Value));
        Assert.True(view.MayEngage(e.Id.Value));
        state.Relations.SetRule(S0, EngagementRule.Free);
        Assert.True(SideView.Of(state, S0).MayEngage(n.Id.Value));
    }
}
