namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Petit calibre, ligne de défense contre parasites et missiles (n° 1820, étend le n° 1703 au canon).</summary>
public class SmallCalibreTests
{
    private static Catalog C => TestData.Catalog;

    [Fact]
    public void Calibre_one_cannons_and_rays_are_the_anti_threat_line()
    {
        Assert.Equal(1, C.Weapon(ModuleCompiler.WeaponIdOf("cannon.light.ref")).Calibre);
        Assert.True(C.Weapon(ModuleCompiler.WeaponIdOf("cannon.light.ref")).IsAntiThreat);
        Assert.Equal(4, C.Weapon(ModuleCompiler.WeaponIdOf("cannon.heavy.ref")).Calibre);
        Assert.False(C.Weapon(ModuleCompiler.WeaponIdOf("cannon.heavy.ref")).IsAntiThreat);
        Assert.True(C.Weapon(ModuleCompiler.WeaponIdOf("ray.light.ref")).IsAntiThreat);
        // Les armes du catalogue sans champ « calibre » restent au calibre 0 : les plans de référence ne bougent pas.
        Assert.All(C.Weapons.Values.Where(w => w.Calibre == 0), w => Assert.False(w.IsAntiThreat));
        Assert.False(C.Weapon("launcher.w1") with { Calibre = 1 } is { IsAntiThreat: true });
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void A_small_cannon_keeps_its_shots_for_the_nearest_swarm(int calibre, bool priority)
    {
        var shooter = ShipBuilder.Create(C, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        int index = Array.FindIndex(shooter.Components, m => m.Weapon?.Family == WeaponFamily.Cannon);
        Assert.True(index >= 0);
        var old = shooter.Components[index];
        var weapon = new ComponentState
        {
            Def = old.Def, Sector = old.Sector, Mount = old.Mount, Weapon = old.Weapon! with { Calibre = calibre },
            CellsAlive = old.CellsAlive, CrewPresent = old.CrewPresent, Powered = true,
        };
        shooter.Components[index] = weapon;
        var hex = Enumerable.Range(0, 6).Select(f => shooter.Hex + Hex.Directions[f] * 5).First(h => Fire.InArc(shooter, weapon, h));
        var fighter = C.Parasite("fighter.mk1");
        var swarm = new SwarmState
        {
            Id = new SwarmId(0), Side = new SideId(1), Parasite = fighter, Count = 4, LeadHitPoints = fighter.HitPoints, Hex = hex, CameFrom = hex,
        };
        var journal = new BattleJournal();
        Fire.Apply(new BattleState { Seed = 1, Impulse = 1, Ships = [shooter], Swarms = [swarm] }, [shooter], journal);

        int shots = weapon.Weapon!.ShotsPerImpulse;
        if (priority)
        {
            var e = Assert.Single(journal.Events, x => x.Type == "ThreatPriority");
            Assert.Equal(swarm.Id.Value, e.Target);
            Assert.Equal(shots, weapon.ReservedShots);
            Assert.True(Disclosure.IsClassified("ThreatPriority"));
        }
        else
        {
            Assert.DoesNotContain(journal.Events, x => x.Type == "ThreatPriority");
            Assert.True(weapon.ReservedShots < shots);
        }
    }

    [Fact]
    public void The_ciws_is_in_the_catalogue_and_only_bench_designs_carry_it()
    {
        Assert.True(C.Weapon("ciws.w1").IsAntiThreat);
        Assert.Equal(C.Weapon("satcannon.w1") with { Id = "ciws.w1", Calibre = 1 }, C.Weapon("ciws.w1"));
        static bool Carries(Core.Definitions.ShipDesign d) =>
            d.Sectors.Values.SelectMany(s => s.Components).Any(c => c.ComponentId == "ciws.mk1");
        Assert.True(Carries(C.Designs["cruiser.bench1820"]));
        Assert.False(Carries(C.Designs["cruiser.ref1"]));
        Assert.Equal(8, C.Designs["carrier.bench1820"].Hangar!["bomber.mk1"]);
        Assert.Equal(6, C.Designs["carrier.ref2"].Hangar!["fighter.mk1"]);
    }
}
