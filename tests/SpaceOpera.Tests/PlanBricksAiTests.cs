namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>Briques des étapes de plan suivies par l'escadre (n° 728) et recherche d'un contact perdu (n° 725).</summary>
public class PlanBricksAiTests
{
    private static readonly SideId Hunter = new(0);

    private static ShipState Ship(int id, int side, Vec2 pos) =>
        ShipBuilder.Create(TestData.Catalog, id, side, side, "escort.ref1", pos, 0);

    /// <summary>
    /// Deux vaisseaux en mission d'engagement ont vu un ennemi en (100, 0) à l'impulse 1, puis l'ont perdu ;
    /// la vue est prise <paramref name="age"/> impulses après ce dernier contact.
    /// </summary>
    private static List<SetThrust> HuntOrders(Temperament temperament, int age)
    {
        var enemy = Ship(9, 1, new Vec2(100, 0));
        var sq = new SquadronState
        {
            Id = new SquadronId(0), Side = Hunter, Mission = Mission.Engage,
            Commander = new Commander(Temperament: temperament),
        };
        var state = new BattleState { Seed = 1, Ships = [Ship(0, 0, Vec2.Zero), Ship(1, 0, new Vec2(0, 1)), enemy], Squadrons = [sq] };
        new BattleRules().Step(state, [], new BattleJournal());
        var contact = state.ContactsOf(Hunter).Find(9);
        Assert.NotNull(contact);
        Assert.Equal(new Vec2(100, 0), contact.LastPosition);
        enemy.Position = new Vec2(5000, 5000);
        // Les chasseurs reviennent à leur position de départ, à l'arrêt : seul compte ce que dit la table de contacts.
        state.Ships[0].Position = Vec2.Zero;
        state.Ships[1].Position = new Vec2(0, 1);
        foreach (var ship in state.Ships) ship.Velocity = Vec2.Zero;
        state.Impulse = 1 + age;
        return [.. new SideAi(Hunter).Decide(SideView.Of(state, Hunter)).OfType<SetThrust>()];
    }

    private static double Bearing(Vec2 from, Vec2 to) => Math.Atan2(to.Y - from.Y, to.X - from.X);

    [Fact]
    public void A_prudent_commander_searches_a_lost_contact_with_the_squadron_concentrated()
    {
        var orders = HuntOrders(Temperament.Prudent, SideAi.ThreatMemoryImpulses + 1);
        Assert.Equal(2, orders.Count);
        Assert.Equal(orders[0].Heading, orders[1].Heading, 1);
        // Un point du cercle balayé autour de la dernière position, pas la dernière position elle-même.
        Assert.NotEqual(Bearing(Vec2.Zero, new Vec2(100, 0)), orders[0].Heading, 2);
    }

    [Fact]
    public void A_bold_commander_disperses_the_squadron_to_search()
    {
        var orders = HuntOrders(Temperament.Bold, SideAi.ThreatMemoryImpulses + 1);
        Assert.True(Math.Abs(orders[0].Heading - orders[1].Heading) > 1,
            $"caps {orders[0].Heading:0.00} et {orders[1].Heading:0.00}");
    }

    [Fact]
    public void A_bold_commander_searches_longer_than_a_prudent_one()
    {
        int age = SideAi.ThreatMemoryImpulses + SideAi.SearchImpulsesPrudent + 1;
        var lastPosition = Bearing(Vec2.Zero, new Vec2(100, 0));
        // Le prudent a renoncé : il reprend sa mission, vers la dernière position connue.
        Assert.Equal(lastPosition, HuntOrders(Temperament.Prudent, age)[0].Heading, 2);
        // Le téméraire cherche encore.
        var bold = HuntOrders(Temperament.Bold, age);
        Assert.NotEqual(bold[0].Heading, bold[1].Heading, 1);
    }

    [Fact]
    public void A_move_step_stops_at_its_last_waypoint_where_a_patrol_loops()
    {
        // Points au centre d'un hexagone : la position d'un vaisseau est un hexagone (n° 1356).
        Vec2[] waypoints = [new Vec2(100, 0), new Vec2(200, 0)];
        // Le vaisseau passe au premier point puis au dernier ; l'IA garde en mémoire le point atteint.
        SetThrust Last(bool plan)
        {
            var sq = new SquadronState { Id = new SquadronId(0), Side = Hunter, Mission = Mission.Patrol, Waypoints = [.. waypoints] };
            var ship = Ship(0, 0, waypoints[0]);
            var state = new BattleState { Seed = 1, Ships = [ship], Squadrons = [sq] };
            if (plan)
                state.Plans[sq.Id] = new PlanProgress
                {
                    Plan = new PlanDef("go", [new StepDef("go", StepBrick.Move, waypoints)]), Step = 0,
                };
            var ai = new SideAi(Hunter);
            ai.Decide(SideView.Of(state, Hunter));
            ship.Position = waypoints[1];
            return ai.Decide(SideView.Of(state, Hunter)).OfType<SetThrust>().Single();
        }

        // Patrouille : au dernier point, le vaisseau repart vers le premier.
        var patrol = Last(plan: false);
        Assert.True(patrol.Throttle > 0);
        Assert.Equal(Math.PI, Math.Abs(patrol.Heading), 6);
        // Étape « se déplacer » : arrivé au dernier point, il y reste.
        Assert.Equal(0, Last(plan: true).Throttle);
    }

    [Fact]
    public void A_move_step_follows_its_waypoints_in_order()
    {
        // Points au centre d'un hexagone : la position d'un vaisseau est un hexagone (n° 1356).
        Vec2[] waypoints = [new Vec2(100, 0), new Vec2(200, 0)];
        var sq = new SquadronState { Id = new SquadronId(0), Side = Hunter, Mission = Mission.Patrol, Waypoints = [.. waypoints] };
        var state = new BattleState { Seed = 1, Ships = [Ship(0, 0, new Vec2(95, 0))], Squadrons = [sq] };
        state.Plans[sq.Id] = new PlanProgress { Plan = new PlanDef("go", [new StepDef("go", StepBrick.Move, waypoints)]), Step = 0 };
        // À moins de 15 du premier point : cap sur le second.
        var thrust = new SideAi(Hunter).Decide(SideView.Of(state, Hunter)).OfType<SetThrust>().Single();
        Assert.Equal(Bearing(new Vec2(95, 0), new Vec2(200, 0)), thrust.Heading, 6);
    }

    /// <summary>Une escadre silencieuse de deux vaisseaux, qui a vu à l'impulse 1 un ennemi à la distance donnée.</summary>
    private static (BattleState State, SquadronState Squadron) Lurking(double enemyDistance)
    {
        var sq = new SquadronState { Id = new SquadronId(0), Side = Hunter, Mission = Mission.Defend, Emission = Emission.Silent };
        var state = new BattleState
        {
            Seed = 1, Squadrons = [sq],
            Ships = [Ship(0, 0, Vec2.Zero), Ship(1, 0, new Vec2(0, 1)), Ship(9, 1, new Vec2(enemyDistance, 0))],
        };
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.NotNull(state.ContactsOf(Hunter).Find(9));
        return (state, sq);
    }

    private static bool LeavesInfiltration(BattleState state) =>
        new SideAi(Hunter).Decide(SideView.Of(state, Hunter)).OfType<SetEmission>().Any(e => e.Emission == Emission.Normal);

    [Fact]
    public void A_silent_squadron_stays_silent_while_the_enemy_is_out_of_reach()
    {
        var (state, _) = Lurking(enemyDistance: 250);
        Assert.False(LeavesInfiltration(state));
    }

    [Fact]
    public void A_silent_squadron_returns_to_normal_emission_when_the_enemy_comes_within_reach()
    {
        var (state, _) = Lurking(enemyDistance: 20);
        Assert.True(LeavesInfiltration(state));
    }

    [Fact]
    public void A_silent_squadron_returns_to_normal_emission_once_it_takes_losses()
    {
        var (state, sq) = Lurking(enemyDistance: 250);
        sq.PointsLost = 1;
        Assert.True(LeavesInfiltration(state));
    }

    [Fact]
    public void A_plan_step_sets_the_emission_of_the_squadron()
    {
        var plan = TestData.Catalog.Plan("embuscade");
        Assert.Equal(Emission.Silent, plan.Steps[0].Emission);
        Assert.Null(plan.Steps[1].Emission);
        Assert.Contains("embuscade", TestData.Catalog.Doctrine("prudente").PlanTypes);

        var sq = new SquadronState { Id = new SquadronId(0), Side = Hunter, Commander = new Commander(Charisma: 100, Squadron: 100) };
        var state = new BattleState { Seed = 1, Ships = [Ship(0, 0, Vec2.Zero)], Squadrons = [sq] };
        var journal = new BattleJournal();
        var rules = new BattleRules();
        rules.Step(state, [new AssignPlan(sq.Id, plan)], journal);
        rules.Step(state, [], journal);
        Assert.Equal(Emission.Silent, sq.Emission);
        Assert.Contains(journal.Events, e => e.Type == "EmissionSet");
    }
}
