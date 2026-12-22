namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Data;

/// <summary>Porteur sous le feu (n° 1703) : mi-cadence, baies volatiles, priorité des petits rayons contre les parasites.</summary>
public class CarrierUnderFireTests
{
    private static Catalog C => TestData.Catalog;

    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(C, id, side, side, design, pos, heading);

    private static BattleJournal Run(BattleState state, int impulses, Func<BattleState, IReadOnlyList<ICommand>>? orders = null)
    {
        var rules = new BattleRules();
        var journal = new BattleJournal();
        for (int i = 0; i < impulses; i++)
            if (rules.Step(state, orders?.Invoke(state) ?? [], journal) is not null) break;
        return journal;
    }

    private static int Launched(BattleJournal journal) =>
        journal.Events.Where(e => e.Type == "ParasitesLaunched").Sum(e => (int)e.Values[1]);

    [Fact]
    public void A_carrier_under_direct_fire_launches_at_half_cadence()
    {
        // Hors de portée : plein débit.
        var calm = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        var far = Ship(1, "battleship.ref1", 1, new Vec2(400, 0), 180);
        var calmJournal = Run(new BattleState { Seed = 1, Ships = [calm, far] }, 1,
            _ => [new LaunchParasites(calm.Id, "fighter.mk1", 100, ParasiteMission.Protect)]);
        Assert.DoesNotContain(calmJournal.Events, e => e.Type == "LaunchUnderFire");
        int full = Launched(calmJournal);
        Assert.Equal(Launch.SortieCeiling(calm), full);

        // Un cuirassé détecté qui tient le porteur dans l'arc et à portée d'une arme directe : mi-cadence, arrondie au-dessus.
        var journal = UnderFire(out var carrier, out var enemy);
        var e = Assert.Single(journal.Events, x => x.Type == "LaunchUnderFire");
        Assert.Equal(carrier.Id.Value, e.Source);
        Assert.Equal(enemy.Id.Value, e.Target);
        Assert.Equal((full + 1) / 2, Launched(journal));
    }

    /// <summary>Un porteur et un cuirassé à 30 cases, orienté pour tenir le porteur dans l'arc d'une arme directe.</summary>
    private static BattleJournal UnderFire(out ShipState carrier, out ShipState enemy)
    {
        for (int heading = 0; heading < 360; heading += 60)
        {
            var c = Ship(0, "carrier.ref1", 0, Vec2.Zero);
            var b = Ship(1, "battleship.ref1", 1, new Vec2(30, 0), heading);
            var journal = Run(new BattleState { Seed = 1, Ships = [c, b] }, 1,
                _ => [new LaunchParasites(c.Id, "fighter.mk1", 100, ParasiteMission.Protect)]);
            if (journal.Events.Any(x => x.Type == "LaunchUnderFire")) { carrier = c; enemy = b; return journal; }
        }
        throw new InvalidOperationException("aucune orientation ne met le porteur sous le feu");
    }

    /// <summary>Porteur dont une seule baie reste en état, seule case vivante de son secteur.</summary>
    private static (ShipState Ship, int Bay) LoneBay()
    {
        var ship = Ship(0, "carrier.ref1", 0, Vec2.Zero);
        int bay = Array.FindIndex(ship.Components, m => m.Def.EffectsOf<Bay>().Any());
        var sector = ship.Components[bay].Sector;
        for (int i = 0; i < ship.Components.Length; i++)
            if (i != bay && (ship.Components[i].Sector == sector || ship.Components[i].Def.EffectsOf<Bay>().Any()))
                ship.Components[i].CellsAlive = 0;
        ship.Components[bay].CellsAlive = 1;
        return (ship, bay);
    }

    private static BattleJournal Destroy(ShipState ship, int bay)
    {
        var journal = new BattleJournal();
        var rng = new RngStream(1, DrawPurpose.Damage, 1, 0);
        Damage.DestroyCell(new BattleState { Seed = 1, Ships = [ship] }, ship, ship.Components[bay].Sector, ref rng, journal, default, 0);
        return journal;
    }

    [Fact]
    public void An_empty_bay_does_not_explode()
    {
        var (ship, bay) = LoneBay();
        foreach (var entry in ship.Hangar) entry.Rearming.Clear();
        var journal = Destroy(ship, bay);
        Assert.True(ship.Components[bay].Destroyed);
        Assert.False(ship.Components[bay].Exploded);
        Assert.DoesNotContain(journal.Events, e => e.Type == "Explosion");
    }

    [Fact]
    public void A_bay_destroyed_while_rearming_explodes_and_its_parasites_are_lost()
    {
        var (ship, bay) = LoneBay();
        var fighters = ship.Hangar.First(h => h.Def.Role == ParasiteRole.Fighter);
        foreach (var entry in ship.Hangar) entry.Rearming.Clear();
        fighters.Rearming.AddRange([5, 5]);
        int occupied = Math.Min(2 * fighters.Def.BaySlots, ship.Components[bay].Def.EffectsOf<Bay>().Sum(b => b.Slots));
        var journal = Destroy(ship, bay);

        Assert.True(ship.Components[bay].Exploded);
        var blast = Assert.Single(journal.Events, e => e.Type == "Explosion" && (int)e.Values[1] == bay);
        Assert.Equal(2 * occupied, (int)blast.Values[2]);
        var lost = Assert.Single(journal.Events, e => e.Type == "ParasitesDestroyed");
        Assert.Equal(blast.Id, lost.Cause);
        Assert.Equal(2 - fighters.Rearming.Count, (int)lost.Values[2]);
        Assert.True(fighters.Rearming.Count < 2);
    }

    [Fact]
    public void A_bay_destroyed_during_a_launch_explodes_but_the_sortie_is_gone()
    {
        var (ship, bay) = LoneBay();
        foreach (var entry in ship.Hangar) entry.Rearming.Clear();
        ship.LaunchingPlaces = 1;
        var journal = Destroy(ship, bay);
        var blast = Assert.Single(journal.Events, e => e.Type == "Explosion" && (int)e.Values[1] == bay);
        Assert.Equal(2, (int)blast.Values[2]);
        Assert.DoesNotContain(journal.Events, e => e.Type == "ParasitesDestroyed");
    }

    [Fact]
    public void Only_a_calibre_one_ray_is_an_anti_threat_ray()
    {
        var reference = C.Weapon(ModuleCompiler.WeaponIdOf("ray.ref"));
        Assert.Equal(2, reference.Calibre);
        Assert.False(reference.IsAntiThreatRay);
        Assert.True((reference with { Calibre = 1 }).IsAntiThreatRay);
        Assert.All(C.Weapons.Values.Where(w => !w.IsCharged), w => Assert.False(w.IsAntiThreatRay));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void A_small_ray_shoots_the_nearest_swarm_before_ships(int calibre, bool intercepts)
    {
        var ray = C.Weapon(ModuleCompiler.WeaponIdOf("ray.ref")) with { Calibre = calibre };
        var def = C.Component("ray.ref");
        var shooter = Ship(0, "escort.ref1", 0, Vec2.Zero);
        int index = -1;
        for (int i = 0; i < shooter.Components.Length; i++)
            if (shooter.Components[i].Weapon?.Family == WeaponFamily.Ray)
            {
                var old = shooter.Components[i];
                shooter.Components[i] = new ComponentState
                {
                    Def = def, Sector = old.Sector, Mount = old.Mount, Weapon = ray, CellsAlive = def.Volume, CrewPresent = def.Crew,
                    Powered = true, Charge = ray.Charge!.Accumulation,
                };
                index = i;
            }
        Assert.True(index >= 0);
        var weapon = shooter.Components[index];
        var hex = Enumerable.Range(0, 6).Select(f => shooter.Hex + Hex.Directions[f] * 5).First(h => Fire.InArc(shooter, weapon, h));
        var swarm = new SwarmState
        {
            Id = new SwarmId(0), Side = new SideId(1), Parasite = C.Parasite("fighter.mk1"), Count = 4,
            LeadHitPoints = C.Parasite("fighter.mk1").HitPoints, Hex = hex, CameFrom = hex,
        };
        int intercepted = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            weapon.Charge = ray.Charge!.Accumulation;
            swarm.Count = 4;
            var journal = new BattleJournal();
            Fire.Apply(new BattleState { Seed = seed, Impulse = 1, Ships = [shooter], Swarms = [swarm] }, [shooter], journal);
            intercepted += journal.Events.Count(e => e.Type == "Intercepted" && e.Source == shooter.Id.Value);
        }
        if (intercepts) Assert.True(intercepted > 0);
        else Assert.Equal(0, intercepted);
    }
}
