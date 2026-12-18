namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>Jauges d'état des capacités (n° 759, 764) et retrait d'un vaisseau (n° 763, 765).</summary>
public class ReadinessTests
{
    private static readonly SideId Side = new(0);

    private static ShipState Ship(int id, string design = "cruiser.ref1", double x = 0) =>
        ShipBuilder.Create(TestData.Catalog, id, 0, 0, design, new Vec2(x, 0), 0);

    private static void Disarm(ShipState ship)
    {
        foreach (var m in ship.Components.Where(m => m.Weapon is not null)) m.CellsAlive = 0;
    }

    private static void EmptyStores(ShipState ship, int keepPercent)
    {
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(s => s.Kind is StockKind.Ammo or StockKind.Ordnance)))
            m.Stock = m.Stock * keepPercent / 100;
    }

    private static (BattleState State, SquadronState Squadron) Line(Temperament temperament, params ShipState[] ships)
    {
        var sq = new SquadronState { Id = new SquadronId(0), Side = Side, Commander = new Commander(Charisma: 100, Squadron: 100, Temperament: temperament) };
        return (new BattleState { Seed = 1, Ships = [.. ships], Squadrons = [sq], ExitPoints = [new Vec2(-50, 0)], ExitRadius = 20 }, sq);
    }

    private static List<ShipId> Detached(BattleState state) =>
        [.. new SideAi(Side).Decide(SideView.Of(state, Side)).OfType<DetachShip>().Select(d => d.Detached)];

    [Fact]
    public void A_new_ship_has_full_gauges()
    {
        Assert.Equal(new Readiness(100, 100, 100), ReadinessRules.Of(Ship(0), []));
    }

    [Fact]
    public void Offense_falls_with_the_weapons_and_with_the_stores()
    {
        var disarmed = Ship(0);
        Disarm(disarmed);
        var state = ReadinessRules.Of(disarmed, []);
        Assert.Equal(0, state.Offense);
        Assert.Equal(100, state.Maneuver);

        var dry = Ship(1);
        EmptyStores(dry, keepPercent: 0);
        int offense = ReadinessRules.Of(dry, []).Offense;
        // Les rayons tirent sans soute : il reste une part d'offensive.
        Assert.InRange(offense, 1, 99);
    }

    [Fact]
    public void Defense_and_maneuver_follow_structure_shields_thrust_and_sensors()
    {
        var ship = Ship(0);
        ship.ShieldPort = 0;
        ship.ShieldStarboard = 0;
        Assert.InRange(ReadinessRules.Of(ship, []).Defense, 60, 70);
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Thrust>().Any())) m.CellsAlive = 0;
        Assert.Equal(50, ReadinessRules.Of(ship, []).Maneuver);
    }

    [Fact]
    public void A_formation_gauge_weighs_ships_by_their_value_and_counts_lost_ships_as_zero()
    {
        var a = Ship(0);
        var b = Ship(1);
        b.Status = ShipStatus.Wreck;
        Assert.Equal(new Readiness(50, 50, 50), ReadinessRules.Of([a, b], []));
    }

    [Fact]
    public void A_disarmed_ship_is_detached_whatever_the_temperament()
    {
        foreach (var temperament in new[] { Temperament.Prudent, Temperament.Bold })
        {
            var spent = Ship(1, x: 10);
            Disarm(spent);
            var (state, _) = Line(temperament, Ship(0), spent);
            Assert.Equal([spent.Id], Detached(state));
        }
    }

    [Fact]
    public void Between_the_thresholds_the_prudent_withdraws_and_the_bold_keeps_the_ship()
    {
        ShipState Worn()
        {
            var ship = Ship(1, "escort.ref1", 10);
            // La moitié des armes hors service, soutes à moitié : entre 25 et 50 d'offensive.
            var weapons = ship.Components.Where(m => m.Weapon is not null).ToList();
            foreach (var m in weapons.Take(weapons.Count / 2)) m.CellsAlive = 0;
            EmptyStores(ship, keepPercent: 60);
            Assert.InRange(ReadinessRules.Of(ship, []).Offense, ReadinessRules.Weak, ReadinessRules.Steady - 1);
            return ship;
        }

        var (prudent, _) = Line(Temperament.Prudent, Ship(0), Worn());
        Assert.Single(Detached(prudent));
        // Le téméraire garde un escorteur usé à côté d'un croiseur : ce n'est pas la pièce à préserver.
        var (bold, _) = Line(Temperament.Bold, Ship(0), Worn());
        Assert.Empty(Detached(bold));
    }

    [Fact]
    public void A_detached_ship_leaves_at_an_exit_point_while_its_squadron_fights_on()
    {
        var spent = Ship(1, x: -40);
        Disarm(spent);
        var (state, sq) = Line(Temperament.Prudent, Ship(0, x: 200), spent);
        var journal = new BattleJournal();
        var rules = new BattleRules();
        var ai = new SideAi(Side);
        for (int i = 0; i < 5 && spent.Status == ShipStatus.Active; i++)
            rules.Step(state, ai.Decide(SideView.Of(state, Side)), journal);
        Assert.Equal(ShipStatus.Escaped, spent.Status);
        Assert.Contains(journal.Events, e => e.Type == "ShipDetached" && e.Source == spent.Id.Value);
        Assert.NotEqual(Maneuver.Disengage, sq.Maneuver);
        Assert.Equal(ShipStatus.Active, state.Ships[0].Status);
    }

    [Fact]
    public void An_attack_step_is_abandoned_when_the_formation_has_no_offense_left()
    {
        var a = Ship(0);
        var (state, sq) = Line(Temperament.Bold, a);
        var plan = new PlanDef("p", [new StepDef("attaque", StepBrick.Attack, []), new StepDef("repli", StepBrick.Wait, [])]);
        var journal = new BattleJournal();
        var rules = new BattleRules();
        rules.Step(state, [new AssignPlan(sq.Id, plan with { Steps = [plan.Steps[0] with { Fallback = "repli" }, plan.Steps[1]] })], journal);
        rules.Step(state, [], journal);
        Assert.DoesNotContain(journal.Events, e => e.Type == "StepAbandoned");

        Disarm(a);
        Assert.Equal(0, PlanRunner.WatchedGauge(state, sq, StepBrick.Attack));
        Assert.True(PlanRunner.IsMet(state, sq, state.Plans[sq.Id], new PlanCondition(ConditionKind.OffenseBelow, 25)));
        Assert.False(PlanRunner.IsMet(state, sq, state.Plans[sq.Id], new PlanCondition(ConditionKind.ManeuverBelow, 25)));
        rules.Step(state, [], journal);
        Assert.Contains(journal.Events, e => e.Type == "StepAbandoned");
        Assert.Equal(1, state.Plans[sq.Id].Step);
    }

    [Fact]
    public void A_broken_formation_that_cannot_maneuver_holds_and_fires_instead_of_fleeing()
    {
        List<ICommand> Orders(bool crippled)
        {
            var ship = Ship(0);
            var enemy = ShipBuilder.Create(TestData.Catalog, 9, 1, 1, "cruiser.ref1", new Vec2(60, 0), 0);
            var (state, sq) = Line(Temperament.Prudent, ship);
            state.Ships.Add(enemy);
            new BattleRules().Step(state, [], new BattleJournal());
            Assert.NotNull(state.ContactsOf(Side).Find(9));
            sq.Broken = true;
            sq.Maneuver = Maneuver.Disengage;
            sq.TargetTrack = 9;
            if (crippled)
                foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Thrust>().Any() || m.Def.EffectsOf<Sensor>().Any())) m.CellsAlive = 0;
            return [.. new SideAi(Side).Decide(SideView.Of(state, Side))];
        }

        Assert.DoesNotContain(Orders(crippled: false), c => c is FireAt);
        Assert.Contains(Orders(crippled: true), c => c is FireAt);
    }
}
