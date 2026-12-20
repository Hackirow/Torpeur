namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Escadres, doctrines, malus de commandement, sortie et IA à trois couches.</summary>
public class SquadronsAiTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, heading);

    private static SquadronState Squadron(int side) => new() { Id = new SquadronId(side), Side = new SideId(side) };

    [Fact]
    public void Doctrines_load_from_the_catalog()
    {
        var d = TestData.Catalog.Doctrine("prudente");
        Assert.Equal(EnergyUse.Shields, d.EnergyPriority[0]);
        Assert.Equal(20, d.RiskAcceptedPercent);
        Assert.Equal(Posture.Cautious, d.Posture);
        Assert.Same(Doctrine.Standard, new Catalog { Components = TestData.Catalog.Components, Designs = TestData.Catalog.Designs }.Doctrine("standard"));
    }

    [Fact]
    public void Command_penalty_is_zero_with_a_working_bridge_and_capped_without_one()
    {
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        Assert.Equal(0, CommandPenalty.PercentOf(ship));
        foreach (var bridge in ship.Components.Where(m => m.Def.EffectsOf<Command>().Any())) bridge.CellsAlive = 0;
        Assert.True(CommandPenalty.CrewAboard(ship) > 4 * 7);
        Assert.Equal(CommandPenalty.Cap, CommandPenalty.PercentOf(ship));
    }

    [Fact]
    public void Command_penalty_counts_5_percent_per_started_step_of_4_crew()
    {
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        int capacity = CommandPenalty.CrewCapacity(ship);
        int crew = CommandPenalty.CrewAboard(ship);
        // Ajoute 5 membres d'équipage au-delà de la capacité : deux tranches entamées, 10 %.
        var extra = ship.Components.First(m => m.Def.Crew > 0);
        extra.CrewPresent += capacity - crew + 5;
        Assert.Equal(10, CommandPenalty.PercentOf(ship));
    }

    [Fact]
    public void Squadron_commands_update_the_squadron_and_reach_its_ships()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var sq = Squadron(0);
        var state = new BattleState { Seed = 1, Ships = [a], Squadrons = [sq] };
        var journal = new BattleJournal();
        new BattleRules().Step(state, [
            new SetInterceptShare(sq.Id, 60),
            new SetPosture(sq.Id, Posture.Aggressive),
            new SetManeuver(sq.Id, Maneuver.CrossT, 7),
            new SetEnergyPriority(sq.Id, [EnergyUse.Shields, EnergyUse.Thrust]),
            new SetMission(sq.Id, Mission.Patrol, [new Vec2(10, 0)]),
            new SetPosture(new SquadronId(9), Posture.Cautious),
        ], journal);
        Assert.Equal(60, a.InterceptReservePercent);
        Assert.Equal(EnergyUse.Shields, a.EnergyPriority[0]);
        Assert.Equal((Posture.Aggressive, Maneuver.CrossT, 7, Mission.Patrol), (sq.Posture, sq.Maneuver, sq.TargetTrack, sq.Mission));
        Assert.Single(journal.Events, e => e.Type == "CommandRejected");
    }

    [Fact]
    public void Energy_priority_follows_the_doctrine_order()
    {
        var shield = TestData.Catalog.Components.Values.First(m => m.EffectsOf<Shield>().Any());
        var thruster = TestData.Catalog.Components.Values.First(m => m.EffectsOf<Thrust>().Any());
        var s = new ComponentState { Def = shield, Sector = Sector.Port };
        var t = new ComponentState { Def = thruster, Sector = Sector.Stern };
        EnergyUse[] shieldsFirst = [EnergyUse.Shields, EnergyUse.Thrust];
        Assert.True(Energy.Priority(s, Sector.Port, shieldsFirst) < Energy.Priority(t, Sector.Port, shieldsFirst));
        Assert.True(Energy.Priority(s, Sector.Port) > Energy.Priority(t, Sector.Port));
    }

    [Fact]
    public void Squadron_breaks_when_losses_exceed_its_accepted_risk()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 0, new Vec2(0, 10));
        var sq = Squadron(0);
        sq.RiskAcceptedPercent = 40;
        var state = new BattleState { Seed = 1, Ships = [a, b], Squadrons = [sq] };
        b.Status = ShipStatus.Destroyed;
        var journal = new BattleJournal();
        new BattleRules().Step(state, [new SetManeuver(sq.Id, Maneuver.Close, null)], journal);
        Assert.True(sq.Broken);
        Assert.Equal(Maneuver.Disengage, sq.Maneuver);
        Assert.Equal(50, sq.LossPercent);
        Assert.Single(journal.Events, e => e.Type == "SquadronBroken");

        // Une escadre rompue garde Disengage.
        new BattleRules().Step(state, [new SetManeuver(sq.Id, Maneuver.Close, null)], journal);
        Assert.Equal(Maneuver.Disengage, sq.Maneuver);
    }

    [Fact]
    public void A_lone_damaged_ship_breaks_before_its_destruction()
    {
        // Pertes en valeur (n° 720) : les cases détruites comptent au prorata, une escadre d'un vaisseau peut rompre.
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var sq = Squadron(0);
        sq.RiskAcceptedPercent = 30;
        a.DestroyedCells[Sector.Port] = a.Design.Cells / 2;
        var state = new BattleState { Seed = 1, Ships = [a], Squadrons = [sq] };
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.Equal(a.Points * (a.Design.Cells / 2) / a.Design.Cells, a.LostPoints);
        Assert.True(sq.Broken);
    }

    [Fact]
    public void Losses_equal_to_the_accepted_risk_do_not_break()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 0, new Vec2(0, 10));
        var sq = Squadron(0);
        sq.RiskAcceptedPercent = 50;
        b.Status = ShipStatus.Destroyed;
        var state = new BattleState { Seed = 1, Ships = [a, b], Squadrons = [sq] };
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.False(sq.Broken);
    }

    [Fact]
    public void Disengaging_ship_escapes_at_an_exit_point_and_the_attacker_is_repelled()
    {
        var a = Ship(0, "patrol.ref2", 0, new Vec2(-45, 0));
        var d = Ship(1, "escort.ref1", 1, new Vec2(400, 0), Math.PI);
        var sq = Squadron(0);
        sq.Maneuver = Maneuver.Disengage;
        var state = new BattleState
        {
            Seed = 1, Ships = [a, d], Squadrons = [sq], Defender = new SideId(1), ExitPoints = [new Vec2(-50, 0)],
        };
        var journal = new BattleJournal();
        var outcome = new BattleRules().Step(state, [], journal);
        Assert.Equal(ShipStatus.Escaped, a.Status);
        Assert.Single(journal.Events, e => e.Type == "ShipEscaped");
        Assert.Equal("AttackerRepelled", outcome?.Reason);
    }

    [Fact]
    public void Ship_not_disengaging_stays_at_an_exit_point()
    {
        var a = Ship(0, "patrol.ref2", 0, new Vec2(-50, 0));
        var state = new BattleState { Seed = 1, Ships = [a], Squadrons = [Squadron(0)], ExitPoints = [new Vec2(-50, 0)] };
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.Equal(ShipStatus.Active, a.Status);
    }

    [Fact]
    public void Side_view_hides_enemy_ships_and_shows_emergence_to_the_defender_only()
    {
        var state = DemoBattle.Setup(1, TestData.Catalog);
        var attacker = SideView.Of(state, new SideId(0));
        var defender = SideView.Of(state, new SideId(1));
        Assert.All(attacker.OwnShips, s => Assert.Equal(new SideId(0), s.Side));
        Assert.All(defender.OwnShips, s => Assert.Equal(new SideId(1), s.Side));
        Assert.NotNull(defender.Emergence);
        Assert.NotNull(attacker.Emergence); // l'arrivant connaît sa propre zone
        Assert.Null(SideView.Of(state, new SideId(2)).Emergence);
    }

    [Fact]
    public void Ai_ignores_the_true_enemy_state_beyond_its_contact_table()
    {
        // Deux états identiques sauf la position vraie d'un ennemi non détecté : mêmes commandes.
        var s1 = DemoBattle.Setup(3, TestData.Catalog);
        var s2 = DemoBattle.Setup(3, TestData.Catalog);
        s2.Ships.First(s => s.Side == new SideId(1)).Position = new Vec2(900, 900);
        var c1 = new SideAi(new SideId(0)).Decide(SideView.Of(s1, new SideId(0)));
        var c2 = new SideAi(new SideId(0)).Decide(SideView.Of(s2, new SideId(0)));
        Assert.Equal(c1, c2);
    }

    [Fact]
    public void Ai_closes_and_fires_on_a_contact()
    {
        var state = DemoBattle.Setup(1, TestData.Catalog);
        IBattleAi ai = new SideAi(new SideId(0));
        var rules = new BattleRules();
        var journal = new BattleJournal();
        IBattleAi defenderAi = new SideAi(new SideId(1));
        for (int i = 0; i < 40 && !journal.Events.Any(e => e.Type is "Hit" or "Miss" or "MissileLaunched"); i++)
            rules.Step(state, [.. ai.Decide(state), .. defenderAi.Decide(state)], journal);
        Assert.Contains(journal.Events, e => e.Type is "Hit" or "Miss" or "MissileLaunched");
        Assert.NotNull(state.Squadrons[0].TargetTrack);
    }

    [Fact]
    public void Ai_battle_is_deterministic_and_ends()
    {
        var (o1, j1) = DemoBattle.Run(7, TestData.Catalog);
        var (o2, j2) = DemoBattle.Run(7, TestData.Catalog);
        Assert.Equal(o1, o2);
        Assert.Equal(j1.Fingerprint(), j2.Fingerprint());
    }

    [Fact]
    public void Patrol_squadron_heads_to_its_first_waypoint_without_contact()
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var sq = Squadron(0);
        sq.Mission = Mission.Patrol;
        sq.Waypoints = [new Vec2(0, 100), new Vec2(100, 100)];
        var state = new BattleState { Seed = 1, Ships = [a], Squadrons = [sq] };
        var thrust = new SideAi(new SideId(0)).Decide(SideView.Of(state, new SideId(0))).OfType<SetThrust>().Single();
        Assert.Equal(Math.PI / 2, thrust.Heading, 6);
        Assert.True(thrust.Throttle > 0);
    }

    [Fact]
    public void Ai_ships_do_not_run_away_past_cruise_speed()
    {
        // Deux escadres qui recopiaient la vitesse l'une de l'autre s'emballaient (impasse porteur contre croiseur).
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("duel.porteur-croiseur"), 1);
        // Accélération intacte : un vaisseau qui perd ses propulseurs garde la vitesse acquise.
        var start = replay.Snapshots[0].Ships.ToDictionary(s => s.Id, SideAi.MaxAcceleration);
        foreach (var state in replay.Snapshots)
            foreach (var ship in state.Ships.Where(s => s.Status == ShipStatus.Active))
            {
                double accel = start[ship.Id];
                // La vitesse se compte en hexagones entiers (n° 1361) : un hexagone de marge pour la quantification.
                Assert.True(ship.Velocity.Length <= accel * (SideAi.CruiseImpulses + 1) + 1,
                    $"impulse {state.Impulse}, vaisseau {ship.Id.Value} : {ship.Velocity.Length:0.00}");
            }
    }
}

public class ParasiteMissionAiTests
{
    [Fact]
    public void Carrier_sends_recon_protects_against_a_cruiser_and_strikes_with_bombers()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("duel.porteur-croiseur") with { ImpulseLimit = 60 }, 1);
        var launches = replay.Journal.Events.Where(e => e.Type == "ParasitesLaunched").ToList();
        var missions = launches.Select(e => (ParasiteMission)(int)e.Values[2]).ToHashSet();
        Assert.Contains(ParasiteMission.Recon, missions);
        Assert.Contains(ParasiteMission.Protect, missions);
        Assert.Contains(ParasiteMission.Strike, missions);
        // Face à un croiseur, sans parasites ennemis à chasser, pas de supériorité (n° 655).
        Assert.DoesNotContain(ParasiteMission.Superiority, missions);
    }
}
