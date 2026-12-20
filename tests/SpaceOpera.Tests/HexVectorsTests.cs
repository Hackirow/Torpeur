namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Tirs, détection, salves et essaims comptés en hexagones (n° 1361, 1363, 1368).</summary>
public class HexVectorsTests
{
    private static ShipState Ship(int id, string design, int side, Hex hex, int facing = 1)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, hex.ToPlane(), Hex.FaceAngle(facing));

    [Fact]
    public void Stepping_toward_a_hex_follows_a_line_one_hex_at_a_time()
    {
        var from = new Hex(-3, 7);
        foreach (var to in new[] { new Hex(11, -2), new Hex(-3, 7), new Hex(-9, 9), new Hex(4, 30), new Hex(-40, 8) })
        {
            int distance = from.DistanceTo(to);
            var previous = from;
            for (int steps = 0; steps <= distance + 2; steps++)
            {
                var at = from.StepToward(to, steps);
                Assert.Equal(Math.Min(steps, distance), from.DistanceTo(at));
                Assert.Equal(distance - Math.Min(steps, distance), at.DistanceTo(to));
                Assert.True(previous.DistanceTo(at) <= 1);
                previous = at;
            }
        }
        Assert.Equal(from, from.StepToward(new Hex(5, 5), -1));
    }

    [Fact]
    public void Range_and_detection_are_counted_in_hexes()
    {
        // À 40 hexagones par la face 0 comme par la limite entre deux faces : même portée, même bruit.
        var a = Ship(0, "battleship.ref1", 0, Hex.Zero);
        var straight = Ship(1, "patrol.ref2", 1, Hex.Directions[0] * 40);
        var oblique = Ship(2, "patrol.ref2", 1, Hex.Directions[0] * 20 + Hex.Directions[1] * 20);
        var cannon = a.Components.First(m => m.Weapon?.Family == WeaponFamily.Cannon);
        Assert.Equal(Fire.HitChance(a, cannon, straight, ContactLevel.Classified), Fire.HitChance(a, cannon, oblique, ContactLevel.Classified), 12);
        Assert.Equal(Detection.Ratio(a.Hex, 10, straight), Detection.Ratio(a.Hex, 10, oblique), 12);
        Assert.Equal(2 * Detection.Ratio(new Hex(80, 0), 10, a), Detection.Ratio(new Hex(40, 0), 10, a), 9);
    }

    [Fact]
    public void A_still_identified_target_stays_unmissable_and_a_moving_one_does_not()
    {
        var target = Ship(1, "patrol.ref2", 1, new Hex(10, 0));
        foreach (var m in target.Components.Where(m => m.Def.EffectsOf<Jammer>().Any())) m.Powered = false;
        Assert.True(Fire.Unmissable(target, ContactLevel.Identified));
        target.Speed = new Hex(0, 1);
        Assert.False(Fire.Unmissable(target, ContactLevel.Identified));
    }

    [Fact]
    public void Dodge_uses_the_difference_of_the_two_hex_vectors()
    {
        var a = Ship(0, "battleship.ref1", 0, Hex.Zero);
        var b = Ship(1, "patrol.ref2", 1, new Hex(40, 0));
        var cannon = a.Components.First(m => m.Weapon?.Family == WeaponFamily.Cannon).Weapon!;
        b.Speed = new Hex(-5, 10); // travers pur : perpendiculaire à la rangée
        double alone = Fire.DodgeFactor(cannon, a, b);
        Assert.True(alone < 1);
        // Le tireur suit la même route : plus de vitesse relative, plus d'esquive.
        a.Speed = b.Speed;
        Assert.Equal(1, Fire.DodgeFactor(cannon, a, b), 12);
        // Au contact, dans le même hexagone, pas d'esquive.
        a.Speed = Hex.Zero;
        b.Hex = a.Hex;
        Assert.Equal(1, Fire.DodgeFactor(cannon, a, b), 12);
    }

    [Fact]
    public void A_launcher_covers_three_faces_and_a_cannon_keeps_its_own()
    {
        // n° 1360 : lanceurs sur 3 faces. Retenu (CODE), provisoire : un lanceur de flanc ajoute la proue à ses 2 faces.
        var ship = Ship(0, "cruiser.ref1", 0, Hex.Zero, facing: 1);
        var launcher = ship.Components.First(m => m.Weapon?.Family == WeaponFamily.Launcher && m.Mount == Mount.Flank);
        int[] flank = launcher.Sector == Sector.Starboard ? [2, 3] : [5, 0];
        int[] other = launcher.Sector == Sector.Starboard ? [5, 0] : [2, 3];
        Assert.All(flank, f => Assert.True(Fire.InArc(ship, launcher, Hex.Directions[f] * 30)));
        Assert.True(Fire.InArc(ship, launcher, Hex.Directions[1] * 30));
        Assert.False(Fire.InArc(ship, launcher, Hex.Directions[4] * 30));
        Assert.False(Fire.InArc(ship, launcher, Hex.Directions[other[0]] * 30 + Hex.Directions[other[1]] * 30));

        var gun = ship.Components.FirstOrDefault(m => m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank);
        if (gun is not null) Assert.False(Fire.InArc(ship, gun, Hex.Directions[1] * 30));

        // Une station garde l'arc de son côté.
        var fort = Ship(1, "fort.ref1", 0, Hex.Zero);
        var battery = fort.Components.First(m => m.Weapon?.Family == WeaponFamily.Launcher);
        int faces = Enumerable.Range(0, Hex.Faces).Count(f => Fire.InArc(fort, battery, Hex.Directions[f] * 30));
        Assert.InRange(faces, 1, 2);
    }

    [Fact]
    public void A_salvo_is_its_own_pawn_and_strikes_in_the_hex_of_its_target()
    {
        var a = Ship(0, "patrol.ref2", 0, Hex.Zero);
        var b = Ship(1, "escort.ref1", 1, Hex.Directions[0] * 150);
        b.InterceptReservePercent = 0;
        var state = new BattleState { Seed = 5, Ships = [a, b] };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        var seen = new Dictionary<int, Hex>();
        for (int i = 0; i < 12; i++)
        {
            rules.Step(state, [], journal);
            foreach (var salvo in state.Swarms.Where(s => s.IsMissile))
            {
                // Chaque salve avance de sa vitesse en hexagones, droit vers sa cible.
                if (seen.TryGetValue(salvo.Id.Value, out var before))
                    Assert.Equal(Math.Min(salvo.Pace, before.DistanceTo(b.Hex)), before.DistanceTo(salvo.Hex));
                seen[salvo.Id.Value] = salvo.Hex;
                Assert.Equal(salvo.Hex.ToPlane(), salvo.Position);
            }
        }
        var strikes = journal.Events.Where(e => e.Type is "MissileHit" or "MissileMiss").ToList();
        Assert.NotEmpty(strikes);
        // 150 hexagones à 40 par impulse, le premier pas étant fait dès l'impulse du lancement : contact au quatrième.
        var launched = journal.Events.First(e => e.Type == "MissileLaunched");
        Assert.Equal(launched.Impulse + 3, strikes[0].Impulse);
    }

    [Fact]
    public void Parasites_fly_hex_by_hex_and_dock_in_the_hex_of_their_carrier()
    {
        var carrier = Ship(0, "carrier.ref2", 0, Hex.Zero);
        var prey = Ship(1, "patrol.ref2", 1, new Hex(60, 0));
        var state = new BattleState { Seed = 2, Ships = [carrier, prey] };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        rules.Step(state, [], journal);
        var bomber = carrier.Hangar.First(h => h.Def.Role == ParasiteRole.Bomber).Def;
        rules.Step(state, [new LaunchParasites(carrier.Id, bomber.Id, 2, ParasiteMission.Strike, prey.Id.Value)], journal);
        var wing = Assert.Single(state.Swarms, s => !s.IsMissile);
        Hex last = wing.Hex;
        for (int i = 0; i < 60 && state.Swarms.Contains(wing); i++)
        {
            rules.Step(state, [], journal);
            Assert.InRange(last.DistanceTo(wing.Hex), 0, wing.Pace);
            Assert.Equal(wing.Hex - last, wing.Speed);
            last = wing.Hex;
        }
        Assert.Contains(journal.Events, e => e.Type is "ParasiteHit" or "ParasiteMiss");
        var docked = journal.Events.FirstOrDefault(e => e.Type == "ParasitesDocked");
        Assert.NotNull(docked);
        Assert.Equal(carrier.Hex, last);
    }
}
