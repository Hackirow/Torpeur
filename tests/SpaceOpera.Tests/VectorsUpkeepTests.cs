namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Lancements, vecteurs, entretien et fin de bataille.</summary>
public class VectorsUpkeepTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, heading);

    private static BattleJournal Run(BattleState state, int impulses, Func<BattleState, IReadOnlyList<ICommand>>? orders = null)
    {
        var rules = new BattleRules();
        var journal = new BattleJournal();
        for (int i = 0; i < impulses; i++)
            if (rules.Step(state, orders?.Invoke(state) ?? [], journal) is not null) break;
        return journal;
    }

    [Fact]
    public void Launchers_guide_their_missiles_through_their_own_links()
    {
        // n° 911, 917, 918, 1027 : plus de conduite de tir ; chaque lanceur suit 2 missiles en vol, tant qu'il est alimenté et fonctionnel.
        var cruiser = Ship(0, "cruiser.ref1", 0, Vec2.Zero);
        int launchers = cruiser.Components.Count(m => m.Weapon?.Family == WeaponFamily.Launcher);
        Assert.True(launchers > 0);
        foreach (var m in cruiser.Components) m.Powered = true;
        Assert.Equal(2 * launchers, Launch.GuidanceCapacity(cruiser));
        cruiser.Components.First(m => m.Weapon?.Family == WeaponFamily.Launcher).CellsAlive = 0;
        Assert.Equal(2 * (launchers - 1), Launch.GuidanceCapacity(cruiser));
        Assert.DoesNotContain(TestData.Catalog.Components.Keys, id => id.StartsWith("firecontrol", StringComparison.Ordinal));
    }

    [Fact]
    public void Swarm_takes_hits_unit_by_unit()
    {
        var swarm = new SwarmState { Id = new SwarmId(0), Side = new SideId(0), Parasite = TestData.Catalog.Parasite("bomber.mk1"), Count = 3, LeadHitPoints = 2 };
        Assert.Equal(0, swarm.TakeHits(1));
        Assert.Equal(1, swarm.TakeHits(2));
        Assert.Equal(2, swarm.Count);
        Assert.Equal(1, swarm.LeadHitPoints);
    }

    [Fact]
    public void Launchers_fire_a_salvo_every_other_impulse_and_missiles_strike()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(0, -150));
        b.InterceptReservePercent = 0;
        var journal = Run(new BattleState { Seed = 5, Ships = [a, b] }, 12);
        var launches = journal.Events.Where(e => e.Type == "MissileLaunched" && e.Source == 0).Select(e => e.Impulse).Distinct().ToList();
        Assert.True(launches.Count >= 3);
        Assert.All(launches.Zip(launches.Skip(1)), p => Assert.True(p.Second - p.First >= 2));
        Assert.Contains(journal.Events, e => e.Type is "MissileHit" or "MissileMiss");
    }

    [Fact]
    public void Launchers_draw_only_ordnance_and_cannons_only_ammo()
    {
        // n° 723 : le lanceur consomme l'ordonnance seule, le canon les munitions ; vider les munitions n'arrête pas les missiles.
        static void Empty(ShipState ship, StockKind kind)
        {
            foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(s => s.Kind == kind))) m.Stock = 0;
        }
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(0, -150));
        b.InterceptReservePercent = 0;
        Empty(a, StockKind.Ammo);
        var journal = Run(new BattleState { Seed = 5, Ships = [a, b] }, 6);
        Assert.Contains(journal.Events, e => e.Type == "MissileLaunched" && e.Source == 0);

        var c = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var d = Ship(1, "escort.ref1", 1, new Vec2(0, -150));
        Empty(c, StockKind.Ordnance);
        journal = Run(new BattleState { Seed = 5, Ships = [c, d] }, 6);
        Assert.DoesNotContain(journal.Events, e => e.Type == "MissileLaunched" && e.Source == 0);
        Assert.Contains(journal.Events, e => e.Type == "OutOfOrdnance" && e.Source == 0);
    }

    [Fact]
    public void Intercept_share_carries_its_remainder_to_the_next_impulse()
    {
        // 50 % de 3 tirs : 1, 2, 1, 2… soit 1,5 en moyenne ; 34 % : 1 par impulse ; 20 % : 0, 1, 0, 1, 1…
        int carry = 0, total = 0;
        for (int impulse = 0; impulse < 10; impulse++) { (int r, carry) = Fire.Reserve(3, 50, carry); total += r; }
        Assert.Equal(15, total);
        carry = 0; total = 0;
        for (int impulse = 0; impulse < 10; impulse++) { (int r, carry) = Fire.Reserve(3, 20, carry); total += r; }
        Assert.Equal(6, total);
        Assert.Equal((3, 0), Fire.Reserve(3, 100, 0));
    }

    [Fact]
    public void Reserved_shots_intercept_incoming_missiles()
    {
        int intercepts = 0;
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
            var b = Ship(1, "escort.ref1", 1, new Vec2(0, -150));
            b.InterceptReservePercent = 100;
            var journal = Run(new BattleState { Seed = seed, Ships = [a, b] }, 15,
                _ => [new EngageFlank(b.Id, Sector.Starboard)]);
            intercepts += journal.Events.Count(e => e.Type == "Intercepted" && e.Source == 1);
        }
        Assert.True(intercepts > 0);
    }

    [Fact]
    public void Bombers_launch_strike_return_and_dock()
    {
        var carrier = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        var enemy = Ship(1, "battleship.ref1", 1, new Vec2(60, 0));
        enemy.InterceptReservePercent = 0;
        int initial = carrier.Hangar.Sum(h => h.Ready);
        var state = new BattleState { Seed = 2, Ships = [carrier, enemy] };
        var journal = Run(state, 30, s => s.Impulse == 0 ? [new LaunchParasites(carrier.Id, "bomber.mk1", 1, ParasiteMission.Strike, enemy.Id.Value)] : []);

        Assert.Contains(journal.Events, e => e.Type == "ParasitesLaunched");
        Assert.Contains(journal.Events, e => e.Type is "ParasiteHit" or "ParasiteMiss");
        Assert.Contains(journal.Events, e => e.Type is "ParasitesDocked" or "ParasitesLost");
        int aboard = carrier.Hangar.Sum(h => h.Ready + h.Rearming.Count);
        int flying = state.Swarms.Where(s => s.Side == carrier.Side).Sum(s => s.Count);
        int lost = journal.Events.Where(e => e.Type == "ParasitesLost").Sum(e => (int)e.Values[0]);
        int shot = journal.Events.Where(e => e.Type == "Intercepted" && e.Source == 1).Sum(e => (int)e.Values[0]);
        Assert.Equal(initial, aboard + flying + lost + shot);
    }

    [Fact]
    public void Sorties_are_capped_by_bays_and_towers()
    {
        // n° 994 : chaque impulse, le plus petit du débit des baies (2 places chacune, n° 993) et des opérations des Tours.
        var carrier = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        var state = new BattleState { Seed = 1, Ships = [carrier] };
        var journal = Run(state, 1, _ => [new LaunchParasites(carrier.Id, "fighter.mk1", 100, ParasiteMission.Protect)]);
        int launched = journal.Events.Where(e => e.Type == "ParasitesLaunched").Sum(e => (int)e.Values[1]);
        int bays = carrier.Components.Count(m => m.Def.EffectsOf<Bay>().Any());
        int towers = carrier.Components.Count(m => m.Def.EffectsOf<FlightControl>().Any());
        Assert.Equal(Math.Min(bays * Bay.DefaultThroughput, towers * 2), Launch.SortieCeiling(carrier));
        Assert.Equal(Launch.SortieCeiling(carrier), launched);
    }

    [Fact]
    public void Without_a_served_tower_nothing_sorties()
    {
        var carrier = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        foreach (var tower in carrier.Components.Where(m => m.Def.EffectsOf<FlightControl>().Any())) tower.CellsAlive = 0;
        var state = new BattleState { Seed = 1, Ships = [carrier] };
        var journal = Run(state, 1, _ => [new LaunchParasites(carrier.Id, "fighter.mk1", 100, ParasiteMission.Protect)]);
        Assert.DoesNotContain(journal.Events, e => e.Type == "ParasitesLaunched");
        Assert.Equal(0, Launch.TowerOperations(carrier));
    }

    [Fact]
    public void Shields_regenerate_and_damage_control_repairs()
    {
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        ship.ShieldPort = 0;
        var damaged = ship.Components.First(m => m.Sector == Sector.Bow);
        damaged.CellsAlive--;
        ship.DestroyedCells[Sector.Bow] = 1;
        var state = new BattleState { Seed = 1, Ships = [ship] };
        var journal = Run(state, 3);
        Assert.True(ship.ShieldPort > 0);
        Assert.True(ship.ShieldPort <= ship.ShieldCapacity(Sector.Port));
        if (ship.Components.Any(m => m.Def.EffectsOf<DamageControl>().Any()))
        {
            Assert.Contains(journal.Events, e => e.Type == "CellRepaired");
            Assert.Equal(0, ship.DestroyedCells[Sector.Bow]);
        }
    }

    [Fact]
    public void Defender_wins_at_impulse_limit_and_attacker_wins_when_defender_is_disarmed()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var d = Ship(1, "patrol.ref2", 1, new Vec2(1_000_000, 0));
        var state = new BattleState { Seed = 1, Ships = [a, d], Defender = d.Side, MaxImpulses = 3 };
        var rules = new BattleRules();
        BattleOutcome? outcome = null;
        while (outcome is null) outcome = rules.Step(state, [], new BattleJournal());
        Assert.Equal(d.Side, outcome.Winner);
        Assert.Equal("ImpulseLimit", outcome.Reason);

        var a2 = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var d2 = Ship(1, "patrol.ref2", 1, new Vec2(1_000_000, 0));
        foreach (var m in d2.Components.Where(m => m.Weapon is not null)) m.CellsAlive = 0;
        outcome = rules.Step(new BattleState { Seed = 1, Ships = [a2, d2], Defender = d2.Side }, [], new BattleJournal());
        Assert.Equal(a2.Side, outcome!.Winner);
        Assert.Equal("DefenderEliminated", outcome.Reason);
    }

    [Fact]
    public void A_stalemate_at_the_impulse_limit_is_a_victory_for_nobody()
    {
        // n° 1687 : plus aucun coup depuis plus d'un step à la limite = point mort, même avec un défenseur.
        BattleOutcome Play(bool lateBlow)
        {
            var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
            var d = Ship(1, "patrol.ref2", 1, new Vec2(1_000_000, 0));
            var state = new BattleState { Seed = 1, Ships = [a, d], Defender = d.Side, MaxImpulses = 150 };
            var rules = new BattleRules();
            var journal = new BattleJournal();
            BattleOutcome? outcome = null;
            while (outcome is null)
            {
                if (lateBlow && state.Impulse == 100) journal.Add(state.Impulse, "Fire", "ShieldHit", a.Id.Value, d.Id.Value, null);
                outcome = rules.Step(state, [], journal);
            }
            return outcome;
        }
        var stalemate = Play(lateBlow: false);
        Assert.Null(stalemate.Winner);
        Assert.Equal("Stalemate", stalemate.Reason);
        var fought = Play(lateBlow: true);
        Assert.Equal(new SideId(1), fought.Winner);
        Assert.Equal("ImpulseLimit", fought.Reason);
    }

    [Fact]
    public void Defender_wins_when_attackers_are_gone()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var d = Ship(1, "patrol.ref2", 1, new Vec2(1_000_000, 0));
        a.Status = ShipStatus.Destroyed;
        var outcome = new BattleRules().Step(new BattleState { Seed = 1, Ships = [a, d], Defender = d.Side }, [], new BattleJournal());
        Assert.Equal(d.Side, outcome!.Winner);
        Assert.Equal("AttackerRepelled", outcome.Reason);
    }

    [Fact]
    public void Full_battle_with_carriers_is_replayable()
    {
        BattleJournal Play(ulong seed)
        {
            var state = new BattleState
            {
                Seed = seed, Defender = new SideId(1), MaxImpulses = 40,
                Ships = [Ship(0, "carrier.ref1", 0, Vec2.Zero), Ship(1, "escort.ref1", 0, new Vec2(0, 20)),
                         Ship(2, "cruiser.ref1", 1, new Vec2(120, 0), Math.PI), Ship(3, "patrol.ref2", 1, new Vec2(120, 20), Math.PI)],
            };
            return Run(state, 40, s => s.Impulse % 5 == 0 ? [new LaunchParasites(new ShipId(0), "bomber.mk1", 2, ParasiteMission.Strike, 2),
                                                               new LaunchParasites(new ShipId(0), "fighter.mk1", 4, ParasiteMission.Protect)] : []);
        }
        Assert.Equal(Play(9).Fingerprint(), Play(9).Fingerprint());
    }

    [Fact]
    public void Each_parasite_category_keeps_to_its_missions()
    {
        var carrier = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        var enemy = Ship(1, "patrol.ref2", 1, new Vec2(60, 0));
        var state = new BattleState { Seed = 1, Ships = [carrier, enemy] };
        // Un chasseur ne frappe pas un vaisseau, un bombardier ne protège pas (n° 655).
        var journal = Run(state, 1, _ => [new LaunchParasites(carrier.Id, "fighter.mk1", 2, ParasiteMission.Strike, enemy.Id.Value),
                                          new LaunchParasites(carrier.Id, "bomber.mk1", 2, ParasiteMission.Protect)]);
        Assert.Equal(2, journal.Events.Count(e => e.Type == "CommandRejected"));
        Assert.DoesNotContain(journal.Events, e => e.Type == "ParasitesLaunched");
    }

    [Fact]
    public void Fighters_on_protect_never_fire_at_ships()
    {
        var carrier = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        var enemy = Ship(1, "patrol.ref2", 1, new Vec2(30, 0));
        var state = new BattleState { Seed = 3, Ships = [carrier, enemy] };
        var journal = Run(state, 10, s => s.Impulse == 0 ? [new LaunchParasites(carrier.Id, "fighter.mk1", 4, ParasiteMission.Protect)] : []);
        Assert.Contains(journal.Events, e => e.Type == "ParasitesLaunched");
        Assert.DoesNotContain(journal.Events, e => e.Type is "ParasiteHit" or "ParasiteMiss");
    }

    [Fact]
    public void Recon_parasite_extends_side_detection()
    {
        // Un patrouilleur loin du porteur, qui le voit sans l'identifier : la reconnaissance l'identifie
        // (chercheur noté −1 − numéro de l'essaim).
        var carrier = Ship(0, "carrier.ref2", 0, Vec2.Zero);
        var far = Ship(1, "patrol.ref2", 1, new Vec2(700, 0));
        var state = new BattleState { Seed = 1, Ships = [carrier, far] };
        var journal = Run(state, 25, s => s.Impulse == 0
            ? [new LaunchParasites(carrier.Id, "recon.mk1", 1, ParasiteMission.Recon, Area: new Vec2(700, 0))] : []);
        var levels = journal.Events.Where(e => e.Type == "ContactLevel" && e.Source == 0 && e.Target == far.Id.Value).ToList();
        Assert.True(levels[0].Values[0] < (double)ContactLevel.Identified);
        Assert.Contains(levels, e => e.Values[0] == (double)ContactLevel.Identified && e.Values[1] < 0);
        Assert.DoesNotContain(journal.Events, e => e.Type is "ParasiteHit" or "ParasiteMiss");
    }
}

