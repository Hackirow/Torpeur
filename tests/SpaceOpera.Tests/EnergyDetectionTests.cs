namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Phase d'énergie et phase de détection (n° 297, 370).</summary>
public class EnergyDetectionTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, 0);

    private static BattleState State(params ShipState[] ships) => new() { Seed = 1, Ships = [.. ships] };

    [Fact]
    public void Production_matches_design_stats_when_intact()
    {
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var state = State(ship);
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.Equal(DesignStats.Compute(ship.Design, TestData.Catalog).EnergyProduced, ship.EnergyProduced);
    }

    [Fact]
    public void Thrusters_draw_power_only_when_ordered()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var state = State(ship);
        var rules = new BattleRules();
        rules.Step(state, [], new BattleJournal());
        Assert.Equal(0, ship.Thrust);
        int idle = ship.EnergySpent;

        rules.Step(state, [new SetThrust(ship.Id, 1, 0)], new BattleJournal());
        Assert.True(ship.Thrust > 0);
        Assert.True(ship.EnergySpent > idle);
        // n° 1361 : la poussée s'accumule en centièmes d'hexagone avant de changer le vecteur.
        Assert.True(ship.Speed.Q > 0 || ship.ThrustCredit > 0);
    }

    [Fact]
    public void Losing_the_reactor_cuts_everything_and_is_journaled()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<EnergyProduction>().Any())) m.CellsAlive = 0;
        var journal = new BattleJournal();
        new BattleRules().Step(State(ship), [new SetThrust(ship.Id, 1, 0)], journal);
        Assert.Equal(0, ship.EnergyProduced);
        Assert.Equal(0, ship.Thrust);
        Assert.Contains(journal.Events, e => e.Type == "EnergyShortfall");
    }

    [Fact]
    public void Generator_burns_condensate_in_proportion_to_the_power_produced()
    {
        // Rapport TEST n° 11 : 5 condensat par emplacement de 12 charges et par step. Croiseur : 72 charges, soit 30 par step.
        var ship = Ship(0, "cruiser.ref1", 0, Vec2.Zero);
        var state = State(ship);
        var rules = new BattleRules();
        int before = Energy.FuelOf(ship);
        for (int i = 0; i < UniversalClock.ImpulsesPerStep; i++) rules.Step(state, [], new BattleJournal());
        Assert.Equal(30, before - Energy.FuelOf(ship));
        Assert.False(ship.GeneratorDry);
    }

    [Fact]
    public void A_dry_generator_cuts_every_module_that_needs_energy_and_keeps_the_speed()
    {
        // n° 1232 : sans condensat, tout module qui demande de l'énergie est inopérant ; le vaisseau garde son inertie (n° 787).
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var state = State(ship);
        var rules = new BattleRules();
        while (ship.Speed == Hex.Zero) rules.Step(state, [new SetThrust(ship.Id, 1, 0)], new BattleJournal());
        var speed = ship.Speed;
        int credit = ship.ThrustCredit;
        Assert.True(speed.Q > 0);

        foreach (var tank in ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(s => s.Kind == StockKind.Fuel))) tank.Stock = 0;
        var journal = new BattleJournal();
        rules.Step(state, [new SetThrust(ship.Id, 1, 0)], journal);
        Assert.True(ship.GeneratorDry);
        Assert.Equal(0, ship.EnergyProduced);
        Assert.Equal(0, ship.Thrust);
        Assert.DoesNotContain(ship.Components, m => m.Powered && m.Def.EnergyDemand > 0);
        Assert.Equal(speed, ship.Speed);
        Assert.Equal(credit, ship.ThrustCredit);
        Assert.Single(journal.Events, e => e.Type == "GeneratorDry");

        // Signalé une seule fois, à l'impulse de l'arrêt.
        var next = new BattleJournal();
        rules.Step(state, [], next);
        Assert.DoesNotContain(next.Events, e => e.Type == "GeneratorDry");
    }

    [Fact]
    public void Every_reference_design_carries_condensate_for_a_one_cycle_engagement()
    {
        // n° 1223 : un engagement dure au moins 1 cycle (20 steps). Aucun plan de référence ne part à sec.
        foreach (var line in Autonomy.Of(TestData.Catalog))
            Assert.True(line.GeneratorSteps >= UniversalClock.StepsPerCycle, $"{line.DesignId} : {line.GeneratorSteps} steps");
    }

    [Fact]
    public void Propulsion_is_served_before_sensors()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var sensor = ship.Components.First(m => m.Def.EffectsOf<Sensor>().Any());
        var thruster = ship.Components.First(m => m.Def.EffectsOf<Thrust>().Any());
        Assert.True(Energy.Priority(thruster, Sector.Port) < Energy.Priority(sensor, Sector.Port));
    }

    [Fact]
    public void Weapons_of_the_other_flank_are_not_served()
    {
        var weapon = new ComponentState
        {
            Def = TestData.Catalog.Component("heavycannon.mk1"), Sector = Sector.Starboard, Mount = Mount.Flank,
            CellsAlive = 2, CrewPresent = 3,
        };
        Assert.Equal(int.MaxValue, Energy.Priority(weapon, Sector.Port));
        Assert.Equal(1, Energy.Priority(weapon, Sector.Starboard));
    }

    [Theory]
    [InlineData(0.99, ContactLevel.None)]
    [InlineData(1, ContactLevel.Detected)]
    [InlineData(2, ContactLevel.Classified)]
    [InlineData(4, ContactLevel.Identified)]
    public void Ratio_thresholds(double ratio, ContactLevel level) => Assert.Equal(level, Detection.LevelOf(ratio));

    [Fact]
    public void Ratio_follows_signal_over_noise()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(1000, 0));
        new BattleRules().Step(State(a, b), [], new BattleJournal());
        double expected = Detection.SensorStrength(a, b.Hex) * Math.Max(40, b.EnergySpent)
                        / ((1 + Detection.JammerCount(b)) * 1000 / 100.0 * 100);
        Assert.Equal(expected, Detection.Ratio(a, b), 9);
    }

    [Fact]
    public void Close_enemy_is_identified_and_far_enemy_is_unseen()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var near = Ship(1, "escort.ref1", 1, new Vec2(50, 0));
        var far = Ship(2, "escort.ref1", 1, new Vec2(1_000_000, 0));
        var state = State(a, near, far);
        new BattleRules().Step(state, [], new BattleJournal());

        var table = state.ContactsOf(a.Side);
        var c = table.Find(near.Id.Value)!;
        Assert.Equal(ContactLevel.Identified, c.Level);
        Assert.Equal("escort.ref1", c.DesignId);
        Assert.Null(table.Find(far.Id.Value));
    }

    [Fact]
    public void Lost_contact_becomes_a_ghost_and_keeps_what_was_learned()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(50, 0));
        var state = State(a, b);
        var rules = new BattleRules();
        rules.Step(state, [], new BattleJournal());
        var seenAt = b.Position;

        b.Position = new Vec2(1_000_000, 0);
        var journal = new BattleJournal();
        rules.Step(state, [], journal);

        var c = state.ContactsOf(a.Side).Find(b.Id.Value)!;
        Assert.True(c.IsGhost(state.Impulse));
        Assert.Equal(ContactLevel.None, c.Level);
        Assert.Equal(ContactLevel.Identified, c.BestLevel);
        Assert.Equal(seenAt, c.LastPosition);
        Assert.Equal("escort.ref1", c.DesignId);
        Assert.Contains(journal.Events, e => e.Type == "ContactLost");
    }

    [Fact]
    public void Jammers_shorten_detection()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(1000, 0));
        new BattleRules().Step(State(a, b), [], new BattleJournal());
        double withJammers = Detection.Ratio(a, b);
        foreach (var m in b.Components.Where(m => m.Def.EffectsOf<Jammer>().Any())) m.Powered = false;
        Assert.True(Detection.Ratio(a, b) > withJammers);
    }

    [Fact]
    public void Clone_copies_modules_and_contacts_deeply()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(50, 0));
        var state = State(a, b);
        new BattleRules().Step(state, [], new BattleJournal());
        var clone = state.Clone();
        clone.Ships[0].Components[0].CellsAlive = 0;
        clone.ContactsOf(a.Side).Find(1)!.Level = ContactLevel.None;
        Assert.NotEqual(0, state.Ships[0].Components[0].CellsAlive);
        Assert.Equal(ContactLevel.Identified, state.ContactsOf(a.Side).Find(1)!.Level);
    }
}
