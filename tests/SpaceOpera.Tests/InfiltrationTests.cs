namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Posture d'infiltration (n° 752) : émission réduite ou silencieuse.</summary>
public class InfiltrationTests
{
    private static (BattleState State, ShipState Ship, SquadronState Squadron) One(Emission emission, string design = "cruiser.ref1")
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, design, Vec2.Zero, 0);
        var sq = new SquadronState { Id = new SquadronId(0), Side = new SideId(0), Emission = emission };
        return (new BattleState { Seed = 1, Ships = [ship], Squadrons = [sq] }, ship, sq);
    }

    private static ShipState Stepped(Emission emission, double throttle = 1)
    {
        var (state, ship, _) = One(emission);
        new BattleRules().Step(state, [new SetThrust(ship.Id, throttle, 0)], new BattleJournal());
        return ship;
    }

    [Fact]
    public void Silent_cuts_thrusters_and_deflectors_and_runs_the_generator_at_a_quarter()
    {
        var normal = Stepped(Emission.Normal);
        var silent = Stepped(Emission.Silent);
        Assert.Equal(Emission.Silent, silent.Emission);
        Assert.Equal(0, silent.Thrust);
        Assert.Equal(Vec2.Zero, silent.Velocity);
        Assert.All(silent.Components.Where(m => m.Def.EffectsOf<Shield>().Any()), m => Assert.False(m.Powered));
        Assert.All(silent.Components.Where(m => m.Def.EffectsOf<Sensor>().Any() && m.Functional), m => Assert.True(m.Powered));
        Assert.Equal(normal.EnergyProduced * 25 / 100, silent.EnergyProduced);
    }

    [Fact]
    public void Reduced_halves_thrust_and_deflector_regeneration()
    {
        var normal = Stepped(Emission.Normal);
        var reduced = Stepped(Emission.Reduced);
        Assert.Equal(normal.EnergyProduced * 50 / 100, reduced.EnergyProduced);
        Assert.True(reduced.Thrust > 0 && reduced.Thrust <= normal.Thrust / 2 + 1e-9);

        int Regen(Emission emission)
        {
            var (state, ship, _) = One(emission);
            var side = ShipState.ShieldSides.First(s => ship.ShieldCapacity(s) > 0);
            ship.SetShield(side, 0);
            new BattleRules().Step(state, [], new BattleJournal());
            return ship.ShieldOf(side);
        }
        int full = Regen(Emission.Normal);
        Assert.True(full > 0);
        Assert.True(Regen(Emission.Reduced) <= full / 2 + 1);
        Assert.Equal(0, Regen(Emission.Silent));
    }

    [Fact]
    public void Lower_emission_lowers_the_signature()
    {
        double Ratio(Emission emission) => Detection.Ratio(new Vec2(500, 0), 10, Stepped(emission));
        double normal = Ratio(Emission.Normal), reduced = Ratio(Emission.Reduced), silent = Ratio(Emission.Silent);
        Assert.True(reduced < normal, $"{reduced} < {normal}");
        Assert.True(silent < reduced, $"{silent} < {reduced}");
    }

    [Fact]
    public void Changing_emission_is_an_order_with_a_command_roll()
    {
        var (state, ship, sq) = One(Emission.Normal);
        sq.Commander = new Commander(Charisma: 100, Squadron: 100);
        var journal = new BattleJournal();
        new BattleRules().Step(state, [new SetEmission(sq.Id, Emission.Silent)], journal);
        Assert.Contains(journal.Events, e => e.Type == "CommandMove");
        Assert.Contains(journal.Events, e => e.Type == "EmissionSet");
        Assert.Equal(Emission.Silent, sq.Emission);
        Assert.Equal(Emission.Silent, ship.Emission);

        var again = new BattleJournal();
        new BattleRules().Step(state, [new SetEmission(sq.Id, Emission.Silent)], again);
        Assert.DoesNotContain(again.Events, e => e.Type == "CommandMove");
    }

    [Fact]
    public void A_scenario_squadron_can_start_silent()
    {
        var catalog = TestData.Catalog;
        var def = catalog.Scenario("duel.patrouille-escorte");
        var silent = def with { Squadrons = [def.Squadrons[0] with { Emission = Emission.Silent }, .. def.Squadrons.Skip(1)] };
        var state = ScenarioBuilder.Build(catalog, silent, 1);
        Assert.Equal(Emission.Silent, state.Squadrons.First(s => s.Id.Value == def.Squadrons[0].Id).Emission);
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "scenarios.json"));
        int at = json.IndexOf("\"id\": 0, \"side\": 0,", StringComparison.Ordinal);
        var loaded = CatalogLoader.LoadScenarios(json[..at] + "\"emission\": \"Silent\", " + json[at..]);
        Assert.Contains(loaded.Values, s => s.Squadrons.Any(q => q.Emission == Emission.Silent));
    }
}

/// <summary>Bruit des tirs (n° 755) : lanceur, puis rayon, puis canon ; il compte à la détection suivante.</summary>
public class FireNoiseTests
{
    [Fact]
    public void Launchers_are_loudest_then_rays_then_cannons()
    {
        Assert.True(Detection.FireNoise(WeaponFamily.Launcher) > Detection.FireNoise(WeaponFamily.Ray));
        Assert.True(Detection.FireNoise(WeaponFamily.Ray) > Detection.FireNoise(WeaponFamily.Cannon));
    }

    [Fact]
    public void Firing_raises_the_signature_seen_by_the_next_detection()
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        ship.Emission = Emission.Silent;
        double quiet = Detection.Ratio(new Vec2(500, 0), 10, ship);
        ship.FireNoise = Detection.FireNoise(WeaponFamily.Cannon);
        double cannon = Detection.Ratio(new Vec2(500, 0), 10, ship);
        ship.FireNoise = Detection.FireNoise(WeaponFamily.Launcher);
        double launcher = Detection.Ratio(new Vec2(500, 0), 10, ship);
        Assert.True(quiet < cannon && cannon < launcher);
    }

    [Fact]
    public void A_battle_records_fire_noise_on_shooters()
    {
        var state = ScenarioBuilder.Build(TestData.Catalog, TestData.Catalog.Scenario("duel.patrouille-escorte"), 3);
        var rules = new BattleRules();
        var ais = new[] { new SpaceOpera.Ai.SideAi(new SideId(0)), new SpaceOpera.Ai.SideAi(new SideId(1)) };
        bool heard = false;
        for (int i = 0; i < 600 && !heard; i++)
        {
            var commands = ais.SelectMany(ai => ((SpaceOpera.Ai.IBattleAi)ai).Decide(state)).ToList();
            if (rules.Step(state, commands, new BattleJournal()) is not null) break;
            heard = state.Ships.Any(s => s.FireNoise > 0);
        }
        Assert.True(heard);
    }
}
