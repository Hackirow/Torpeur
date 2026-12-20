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
    [InlineData(1, 10, 0, 0)]   // saturation contre armure 10 : rien ne passe (base 100, n° 1436, 1438)
    [InlineData(4, 40, 30, 3)]  // canon lourd contre armure 40 : 3 passent
    [InlineData(3, 40, 20, 1)]  // rayon contre armure 40 : 1 passe
    [InlineData(3, 40, 26, 2)]  // écart de 14 points : arrondi à 1 case arrêtée
    [InlineData(3, 40, 25, 1)]  // écart de 15 points : arrondi à 2 cases arrêtées
    public void Armor_rule(int damage, int armor, int penetration, int expected)
        => Assert.Equal(expected, Damage.AfterArmor(damage, armor, penetration));

    [Fact]
    public void Weapon_arcs_follow_mounts()
    {
        var ship = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var port = ship.Components.First(m => m.Weapon is not null && m.Sector == Sector.Port && m.Mount == Mount.Flank);
        var stern = ship.Components.First(m => m.Weapon is not null && m.Mount == Mount.Retreat);
        // Cap à l'est (face 1) : bâbord tient les faces 5 et 0, tribord les faces 2 et 3, la poupe la face 4 (n° 1359, 1360).
        Assert.True(Fire.InArc(ship, port, Hex.Directions[5] * 50));
        Assert.True(Fire.InArc(ship, port, Hex.Directions[0] * 50));
        Assert.False(Fire.InArc(ship, port, Hex.Directions[2] * 50));
        Assert.False(Fire.InArc(ship, port, Hex.Directions[1] * 50));
        Assert.True(Fire.InArc(ship, stern, Hex.Directions[4] * 50));
        Assert.False(Fire.InArc(ship, stern, Hex.Directions[1] * 50));
        Assert.False(Fire.InArc(ship, stern, Hex.Directions[3] * 50));
    }

    [Fact]
    public void Hit_chance_follows_track_level()
    {
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "battleship.ref1", 1, new Vec2(0, 10));
        new BattleRules().Step(new BattleState { Seed = 1, Ships = [a, b] }, [], new BattleJournal());
        b.Velocity = new Vec2(1, 0);
        foreach (var m in b.Components.Where(m => m.Def.EffectsOf<Jammer>().Any())) m.Powered = false;
        var ray = a.Components.First(m => m.Weapon?.Family == WeaponFamily.Ray && m.Sector == Sector.Port);
        double identified = Fire.HitChance(a, ray, b, ContactLevel.Identified);
        double classified = Fire.HitChance(a, ray, b, ContactLevel.Classified);
        double detected = Fire.HitChance(a, ray, b, ContactLevel.Detected);
        Assert.InRange(identified, 0, 1);
        Assert.True(detected < classified && classified <= identified);
    }

    [Theory]
    [InlineData(ContactLevel.Identified, 1.5)]
    [InlineData(ContactLevel.Classified, 1.0)]
    [InlineData(ContactLevel.Detected, 0.5)]
    [InlineData(ContactLevel.None, 0.0)]
    public void Track_factor_follows_n897(ContactLevel level, double expected) => Assert.Equal(expected, Fire.TrackFactor(level));

    [Fact]
    public void Revised_formula_multiplies_base_range_track_dodge_and_skill()
    {
        // n° 902 : base × portée × piste × esquive × compétence, sans taille ni bonus de senseur (n° 899).
        var a = Ship(0, "battleship.ref1", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 1, new Vec2(0, 40));
        var weapon = a.Components.First(m => m.Weapon?.Family == WeaponFamily.Cannon);
        var cannon = weapon.Weapon!;
        b.Velocity = new Vec2(cannon.Range / 4, 0); // transverse : le quart de la vitesse de l'obus
        int distance = a.Hex.DistanceTo(b.Hex); // portée comptée en hexagones (n° 1363)
        double expected = cannon.Accuracy * (1 - cannon.Falloff * distance / cannon.Range) * 1.0 * 0.75 * 1.25;
        Assert.Equal(expected, Fire.HitChance(a, weapon, b, ContactLevel.Classified, 0, 125), 9);
        Assert.Equal(0.75, Fire.DodgeFactor(cannon, a, b), 9);
        // Une vitesse radiale ne fait pas esquiver.
        b.Speed = (b.Hex - a.Hex) * 1;
        Assert.Equal(1, Fire.DodgeFactor(cannon, a, b), 9);
    }

    [Fact]
    public void Still_identified_target_is_unmissable()
    {
        // n° 903 : cible immobile et identifiée touchée à 100 %.
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 1, new Vec2(0, 70));
        var weapon = a.Components.First(m => m.Weapon is not null);
        b.Velocity = Vec2.Zero;
        Assert.Equal(1, Fire.HitChance(a, weapon, b, ContactLevel.Identified, 0, 75));
        Assert.True(Fire.HitChance(a, weapon, b, ContactLevel.Classified) < 1);
    }

    [Fact]
    public void Jammer_lowers_the_track_one_notch()
    {
        // n° 901 : identifiée → classée, classée → détectée ; une piste détectée le reste.
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 1, new Vec2(0, 50));
        new BattleRules().Step(new BattleState { Seed = 1, Ships = [a, b] }, [], new BattleJournal());
        Assert.True(Detection.JammerCount(b) > 0);
        Assert.Equal(ContactLevel.Classified, Fire.FiringTrack(ContactLevel.Identified, b));
        Assert.Equal(ContactLevel.Detected, Fire.FiringTrack(ContactLevel.Classified, b));
        Assert.Equal(ContactLevel.Detected, Fire.FiringTrack(ContactLevel.Detected, b));
        foreach (var m in b.Components.Where(m => m.Def.EffectsOf<Jammer>().Any())) m.Powered = false;
        Assert.Equal(ContactLevel.Identified, Fire.FiringTrack(ContactLevel.Identified, b));
    }

    [Fact]
    public void Fire_solution_is_rolled_once_per_engaged_target()
    {
        // n° 908 : un move par cible engagée, gardé ; 125, 100 ou 75.
        var a = Ship(0, "patrol.ref2", 0, Vec2.Zero);
        var b = Ship(1, "patrol.ref2", 1, new Vec2(0, 50));
        var state = new BattleState { Seed = 7, Ships = [a, b] };
        var journal = new BattleJournal();
        int first = Fire.FireSolution(state, a, b, journal);
        state.Impulse = 5;
        Assert.Equal(first, Fire.FireSolution(state, a, b, journal));
        Assert.Contains(first, new[] { 75, 100, 125 });
        Assert.Single(journal.Events, e => e.Type == "FireSolution");
    }

    [Fact]
    public void Ray_loses_damage_with_distance()
    {
        var ray = TestData.Catalog.Weapon("ray.w1");
        Assert.Equal(3, Fire.HullDestructionAt(ray, 0));
        Assert.Equal(2, Fire.HullDestructionAt(ray, 50));
        Assert.Equal(4, Fire.HullDestructionAt(TestData.Catalog.Weapon("heavycannon.w1"), 70));
    }

    private static (BattleState, BattleJournal) Broadside(ulong seed, int impulses)
    {
        var a = Ship(0, "escort.ref1", 0, Vec2.Zero);
        var b = Ship(1, "escort.ref1", 1, new Vec2(0, -40));
        var state = new BattleState { Seed = seed, Ships = [a, b] };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        for (int i = 0; i < impulses; i++)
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
        foreach (var m in ship.Components.Where(m => m.Sector == Sector.Core && !m.Def.Volatile)) m.CellsAlive = 0;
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
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<EnergyProduction>().Any())) m.CellsAlive = 0;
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

    [Fact]
    public void Flank_deflector_absorbs_a_hit_on_the_bow_quarter_but_not_dead_ahead()
    {
        // n° 1360 : le déflecteur couvre les deux faces de son flanc ; sur la face voisine de la proue côté bâbord, le coup arrive par
        // la première face de bâbord et le déflecteur l'absorbe ; droit devant, proue nue : aucun bouclier.
        var weapon = TestData.Catalog.Weapons.Values.First(w => w.ShieldDisruption > 0) with { HullDestruction = 1 };
        ShipState Cruiser() { var c = ShipBuilder.Create(TestData.Catalog, 1, 1, 1, "cruiser.ref1", Vec2.Zero, 0); c.ResetShields(); return c; }
        var quarter = Cruiser();
        int port = quarter.ShieldOf(Sector.Port);
        var from = Hex.Directions[0] * 50; // première face de bâbord pour un cap à l'est
        Damage.Apply(new BattleState { Seed = 1, Ships = [quarter] }, [new PendingHit(new ShipId(9), quarter.Id, weapon, from, 1, default)], new BattleJournal());
        Assert.Equal(port - weapon.ShieldDisruption, quarter.ShieldOf(Sector.Port));
        Assert.Equal(0, quarter.DestroyedCells.Values.Sum());

        var ahead = Cruiser();
        var journal = new BattleJournal();
        Damage.Apply(new BattleState { Seed = 1, Ships = [ahead] }, [new PendingHit(new ShipId(9), ahead.Id, weapon, Hex.Directions[1] * 50, 1, default)], journal);
        Assert.Equal(port, ahead.ShieldOf(Sector.Port));
        Assert.DoesNotContain(journal.Events, e => e.Type == "ShieldHit");
    }
}
