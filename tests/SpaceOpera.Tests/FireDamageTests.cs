namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Data;

/// <summary>Tirs directs (n° 289, 291) et dégâts (n° 292, 33, P6, P7).</summary>
public class FireDamageTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, heading);

    [Theory]
    [InlineData(4, 3, 6, 0, 3)]   // le bouclier absorbe tout
    [InlineData(4, 3, 1, 3, 0)]   // 2 dégâts aux boucliers en excès sur 3 : 4 × 2/3 ≈ 3 passent
    [InlineData(1, 2, 0, 1, 0)]   // bouclier vide
    public void Shield_rule(int hullDestruction, int shieldDisruption, int stock, int expectedThrough, int expectedStock)
    {
        int s = stock;
        Assert.Equal(expectedThrough, Damage.AfterShield(hullDestruction, shieldDisruption, ref s));
        Assert.Equal(expectedStock, s);
    }

    [Theory]
    [InlineData(1, 1, 0, 0)]   // saturation contre armure 1 : rien ne passe
    [InlineData(4, 4, 3, 3)]   // canon lourd contre armure 4 : 3 passent
    [InlineData(3, 4, 2, 1)]   // rayon contre armure 4 : 1 passe
    public void Armor_rule(int damage, int armor, int penetration, int expected)
        => Assert.Equal(expected, Damage.AfterArmor(damage, armor, penetration));

    [Fact]
    public void Weapon_arcs_follow_mounts()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var port = ship.Modules.First(m => m.Weapon is not null && m.Sector == Sector.Port && m.Mount == Mount.Flank);
        var stern = ship.Modules.First(m => m.Weapon is not null && m.Mount == Mount.Retreat);
        Assert.True(Fire.InArc(ship, port, new Vec2(0, 50)));
        Assert.False(Fire.InArc(ship, port, new Vec2(0, -50)));
        Assert.True(Fire.InArc(ship, stern, new Vec2(-50, 0)));
        Assert.False(Fire.InArc(ship, stern, new Vec2(50, 0)));
    }

    [Fact]
    public void Hit_chance_is_clamped_and_follows_contact_level()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "battleship.ref1", 1, new Vec2(0, 10));
        new BattleRules().Step(new BattleState { Seed = 1, Ships = [a, b] }, [], new BattleJournal());
        var ray = a.Modules.First(m => m.Weapon?.Family == WeaponFamily.Ray && m.Sector == Sector.Port);
        double identified = Fire.HitChance(a, ray, b, ContactLevel.Identified);
        double detected = Fire.HitChance(a, ray, b, ContactLevel.Detected);
        Assert.InRange(identified, Fire.MinChance, Fire.MaxChance);
        Assert.True(detected < identified);
    }

    [Fact]
    public void Ray_loses_damage_with_distance()
    {
        var ray = TestData.Catalog.Weapon("ray.w1");
        Assert.Equal(3, Fire.HullDestructionAt(ray, 0));
        Assert.Equal(2, Fire.HullDestructionAt(ray, 50));
        Assert.Equal(4, Fire.HullDestructionAt(TestData.Catalog.Weapon("heavycannon.w1"), 70));
    }

    private static (BattleState, BattleJournal) Broadside(ulong seed, int rounds)
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(0, 40));
        var state = new BattleState { Seed = seed, Ships = [a, b] };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        for (int i = 0; i < rounds; i++)
            rules.Step(state, [new EngageFlank(a.Id, Sector.Port), new EngageFlank(b.Id, Sector.Starboard)], journal);
        return (state, journal);
    }

    [Fact]
    public void Broadside_exchange_destroys_cells_and_is_replayable()
    {
        var (state, journal) = Broadside(7, 20);
        Assert.Contains(journal.Events, e => e.Type == "Hit");
        Assert.Contains(journal.Events, e => e.Type == "CellDestroyed");
        Assert.All(state.Ships, s => Assert.True(s.DestroyedCells.Values.Sum() > 0));
        Assert.Equal(journal.Fingerprint(), Broadside(7, 20).Item2.Fingerprint());
        Assert.NotEqual(journal.Fingerprint(), Broadside(8, 20).Item2.Fingerprint());
    }

    [Fact]
    public void Full_magazine_explodes_and_empty_core_destroys_the_ship()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        foreach (var m in ship.Modules.Where(m => m.Sector == Sector.Core && !m.Def.Volatile)) m.CellsAlive = 0;
        var state = new BattleState { Seed = 1, Ships = [ship] };
        var journal = new BattleJournal();
        var rng = new RngStream(1, DrawPurpose.Damage, 1, 0);
        Damage.DestroyCell(state, ship, Sector.Core, ref rng, journal, new Core.Journal.EventId(0), 0);
        Assert.Contains(journal.Events, e => e.Type == "Explosion");
        Assert.Equal(ShipStatus.Destroyed, ship.Status);
    }

    [Fact]
    public void Losing_the_last_reactor_leaves_a_wreck()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        foreach (var m in ship.Modules.Where(m => m.Def.EffectsOf<EnergyProduction>().Any())) m.CellsAlive = 0;
        var state = new BattleState { Seed = 1, Ships = [ship] };
        var journal = new BattleJournal();
        var rng = new RngStream(1, DrawPurpose.Damage, 1, 0);
        Damage.DestroyCell(state, ship, Sector.Bow, ref rng, journal, new Core.Journal.EventId(0), 0);
        Assert.Equal(ShipStatus.Wreck, ship.Status);
    }

    [Fact]
    public void Destroyed_cells_raise_the_chance_to_reach_the_core()
    {
        var ship = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var state = new BattleState { Seed = 3, Ships = [ship] };
        var journal = new BattleJournal();
        var rng = new RngStream(3, DrawPurpose.Damage, 1, 0);
        int portCells = ship.Design.Sectors[Sector.Port].Cells;
        for (int i = 0; i < portCells + 2 && ship.Status == ShipStatus.Active; i++)
            Damage.DestroyCell(state, ship, Sector.Port, ref rng, journal, new Core.Journal.EventId(0), 0);
        Assert.Contains(journal.Events, e => e.Type == "CorePenetration");
    }
}
