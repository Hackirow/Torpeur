namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Terrain neutre (n° 776-778) : figures X, X direct et V (n° 1654), armes de prédilection.</summary>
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
        return def with { Squadrons = [sq0, sq1] };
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
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.x-direct"), 1);
        Assert.Equal(Maneuver.Pass, replay.Snapshots[0].Squadrons[0].Maneuver);
        foreach (var state in replay.Snapshots)
            foreach (var sq in state.Squadrons.Where(s => !s.Broken))
                Assert.Equal(Maneuver.Pass, sq.Maneuver);
    }

    /// <summary>
    /// Deux cuirassés en passe, placés après le croisement : A file vers +X, B vers −X. Une fois le contact établi, on
    /// regarde l'ordre de poussée de A. Le jeu réel n'est pas joué jusqu'au croisement : l'IA peut détacher un
    /// vaisseau trop abîmé (n° 765) avant.
    /// </summary>
    private static SetThrust ThrustAfterCrossing(double gap)
    {
        var state = ScenarioBuilder.Build(TestData.Catalog, OneOnOne("pyramide.x-direct", "battleship.ref1", "battleship.ref1"), 1);
        var rules = new BattleRules();
        var journal = new BattleJournal();
        var ais = new IBattleAi[] { new SideAi(new SideId(0)), new SideAi(new SideId(1)) };
        for (int i = 0; i < 5; i++) rules.Step(state, ais.SelectMany(ai => ai.Decide(state)).ToList(), journal);
        var (a, b) = (state.Ships[0], state.Ships[1]);
        // Vitesse entière en hexagones (n° 1361), sous la vitesse de croisière.
        double v = Math.Floor(SideAi.MaxAcceleration(a) * SideAi.CruiseImpulses);
        (a.Position, a.Velocity, a.Heading) = (new Vec2(200 + gap, 0), new Vec2(v, 0), 0);
        (b.Position, b.Velocity, b.Heading) = (new Vec2(200, 0), new Vec2(-v, 0), Math.PI);
        rules.Step(state, [], journal); // la table de contacts prend les nouvelles positions
        Assert.Equal(Maneuver.Pass, state.Squadrons[0].Maneuver);
        return ais[0].Decide(state).OfType<SetThrust>().Single(t => t.Target == a.Id);
    }

    [Fact]
    public void Pass_keeps_going_away_inside_the_longest_range()
    {
        var thrust = ThrustAfterCrossing(100); // portée la plus longue : lanceurs, 200
        Assert.True(thrust.Throttle == 0 || Math.Cos(thrust.Heading) > 0, $"poussée {thrust.Throttle:0.00} cap {thrust.Heading:0.00}");
    }

    [Fact]
    public void Pass_turns_back_beyond_the_longest_range()
    {
        var thrust = ThrustAfterCrossing(260);
        Assert.True(thrust.Throttle > 0 && Math.Cos(thrust.Heading) < 0, $"poussée {thrust.Throttle:0.00} cap {thrust.Heading:0.00}");
    }

    [Theory]
    [InlineData(300, true, SideAi.XPassPhase.Approach)]
    [InlineData(150, true, SideAi.XPassPhase.Brake)]
    [InlineData(80, true, SideAi.XPassPhase.Pivot)]
    [InlineData(80, false, SideAi.XPassPhase.Pivot)]
    [InlineData(150, false, SideAi.XPassPhase.Away)]
    [InlineData(300, false, SideAi.XPassPhase.Approach)]
    public void X_pass_runs_in_three_times(double distance, bool closing, SideAi.XPassPhase expected)
    {
        // Plus longue portée 200, pivot à 50 % : 100 cases (n° 1618).
        Assert.Equal(expected, SideAi.XPassPhaseOf(distance, closing, 200, 50));
    }

    [Fact]
    public void Doctrine_sets_the_pivot_late_for_the_bold_and_early_for_the_prudent()
    {
        int Pivot(string id) => TestData.Catalog.Doctrine(id).PivotPercent;
        Assert.True(Pivot("offensive") < Pivot("standard") && Pivot("standard") < Pivot("prudente"));
        // À 60 % de portée, le prudent a déjà pivoté, pas le téméraire.
        Assert.Equal(SideAi.XPassPhase.Pivot, SideAi.XPassPhaseOf(120, true, 200, Pivot("prudente")));
        Assert.Equal(SideAi.XPassPhase.Brake, SideAi.XPassPhaseOf(120, true, 200, Pivot("offensive")));
    }

    [Fact]
    public void X_pass_brakes_stern_first_inside_the_longest_range()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.x"), 1);
        Assert.Equal(Maneuver.XPass, replay.Snapshots[0].Squadrons[0].Maneuver);
        // Un cuirassé du camp 0 qui se rapproche à portée regarde à l'opposé de l'ennemi à au moins un impulse.
        bool sternFirst = replay.Snapshots.Any(s =>
        {
            var a = s.Ships.FirstOrDefault(x => x.Side.Value == 0 && x.Status == ShipStatus.Active);
            var b = s.Ships.Where(x => x.Side.Value == 1 && x.Status == ShipStatus.Active).OrderBy(x => (x.Position - (a?.Position ?? default)).Length).FirstOrDefault();
            if (a is null || b is null) return false;
            var r = b.Position - a.Position;
            double d = r.Length;
            return d < SideAi.OuterRange(a) && d > SideAi.OuterRange(a) * 0.5
                && Math.Cos(a.Heading - Math.Atan2(r.Y, r.X)) < -0.5;
        });
        Assert.True(sternFirst);
    }

    [Fact]
    public void Parallel_formations_run_the_same_way()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.v"), 1);
        var state = replay.Snapshots[20];
        double Vy(int side) => state.Ships.Where(s => s.Side.Value == side && s.Status == ShipStatus.Active).Average(s => s.Velocity.Y);
        Assert.True(Vy(0) > 0.5 && Vy(1) > 0.5, $"{Vy(0):0.00} / {Vy(1):0.00}");
    }

    [Fact]
    public void Chosen_engagement_range_is_held_in_parallel()
    {
        static double Settled(BattleReplay replay)
        {
            var d = replay.Snapshots
                .Where(s => s.Ships.All(x => x.Status == ShipStatus.Active))
                .Select(s => s.Ships[0].Hex.DistanceTo(s.Ships[1].Hex)).ToList();
            Assert.True(d.Count >= 8);
            return d.TakeLast(8).Average();
        }
        // Deux cuirassés : par défaut ils ferment vers la distance du canon (64) ; à 200 demandés, ils restent plus loin.
        // Avec les plans du n° 1617 (lanceurs au quart), le duel se décide vite sous 150 : on demande la portée des lanceurs.
        // On compare la distance tenue sur les 8 derniers impulses où les deux sont en ligne, en hexagones.
        var near = Settled(BattleRunner.Play(TestData.Catalog, OneOnOne("pyramide.v", "battleship.ref1", "battleship.ref1"), 1));
        var far = Settled(BattleRunner.Play(TestData.Catalog, OneOnOne("pyramide.v", "battleship.ref1", "battleship.ref1", 200), 1));
        Assert.True(far > near + 25, $"{near:0} contre {far:0}");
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

/// <summary>Figures T et M (n° 1654, 1655) et brouillage ambiant de la carte.</summary>
public class FigureTmTests
{
    [Fact]
    public void In_the_T_the_battleships_hold_their_broadside_at_the_reach_of_their_flank_battery()
    {
        // Batterie de flanc du cuirassé : lanceurs à 200 cases (n° 1694, IA-P14).
        Assert.Equal(200, SideAi.FlankReach(ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "battleship.ref1", Vec2.Zero, 0)), 6);
        // IA-P13 : à portée de ses armes de flanc, un cuirassé présente le flanc au plus proche croiseur.
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.t"), 1);
        bool broadside = replay.Snapshots.Any(s => s.Ships.Where(a => a.Side.Value == 0 && a.Status == ShipStatus.Active).Any(a =>
        {
            var enemy = s.Ships.Where(b => b.Side.Value == 1 && b.Status == ShipStatus.Active).OrderBy(b => (b.Position - a.Position).Length).FirstOrDefault();
            if (enemy is null || (enemy.Position - a.Position).Length > 200) return false;
            var r = enemy.Position - a.Position;
            double rel = Math.Abs(Math.IEEERemainder(a.Heading - Math.Atan2(r.Y, r.X), 2 * Math.PI));
            return rel > Math.PI / 3 && rel < 2 * Math.PI / 3;
        }));
        Assert.True(broadside);
    }

    [Fact]
    public void T_figure_is_held_and_takes_station_ahead_of_the_enemy_bow()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("pyramide.t"), 1);
        // Tenue tant que l'escadre n'est pas rompue (la rupture passe en Disengage).
        Assert.All(replay.Snapshots.TakeWhile(s => !s.Squadrons[0].Broken), s => Assert.Equal(Maneuver.CrossT, s.Squadrons[0].Maneuver));
        // À un impulse au moins, un cuirassé est devant la proue d'un croiseur en marche, dans l'axe de sa route
        // (les croiseurs, offensifs, foncent ; la position la plus nette est à l'approche).
        bool ahead = replay.Snapshots.Any(s => s.Ships.Where(a => a.Side.Value == 0 && a.Status == ShipStatus.Active).Any(a =>
            s.Ships.Where(b => b.Side.Value == 1 && b.Status == ShipStatus.Active && b.Velocity.Length > 0.1).Any(b =>
            {
                var r = a.Position - b.Position;
                double cos = (r.X * b.Velocity.X + r.Y * b.Velocity.Y) / (r.Length * b.Velocity.Length);
                return r.Length < 400 && cos > 0.9;
            })));
        Assert.True(ahead);
    }

    [Fact]
    public void Melee_closes_to_contact_under_clutter()
    {
        var def = TestData.Catalog.Scenario("pyramide.m");
        Assert.Equal(100, def.ClutterPercent);
        Assert.All(def.Squadrons, q => Assert.Single(q.Ships)); // ordre dispersé : un vaisseau par escadre
        // Un cuirassé contre un cuirassé : chacun referme jusqu'au contact (l'inertie peut le faire dépasser).
        var duel = def with { Squadrons = [
            def.Squadrons[0] with { Ships = [new ScenarioShip("battleship.ref1", new Vec2(0, 0), 0)] },
            def.Squadrons[3] with { Ships = [new ScenarioShip("battleship.ref1", new Vec2(60, 30), 180)] }] };
        var replay = BattleRunner.Play(TestData.Catalog, duel, 1);
        Assert.Equal(Maneuver.Melee, replay.Snapshots[0].Squadrons[0].Maneuver);
        bool contact = replay.Snapshots.Any(s => s.Ships.Where(a => a.Side.Value == 0 && a.Status == ShipStatus.Active).Any(a =>
            s.Ships.Any(b => b.Side.Value == 1 && b.Status == ShipStatus.Active && a.Hex.DistanceTo(b.Hex) <= 3)));
        Assert.True(contact);
    }

    [Fact]
    public void Clutter_adds_to_detection_noise()
    {
        var a = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        var b = ShipBuilder.Create(TestData.Catalog, 1, 1, 1, "cruiser.ref1", new Vec2(100, 0), 180);
        double clear = Detection.Ratio(a.Hex, 100, b), cluttered = Detection.Ratio(a.Hex, 100, b, 100);
        Assert.True(clear > 0);
        Assert.Equal(clear / 2, cluttered, 9);
    }
}
