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
    public void A_flank_launcher_covers_its_two_faces_and_an_axis_launcher_three()
    {
        // N° 1692 : un lanceur de flanc ne couvre que les 2 faces de son flanc ; dans l'axe, il en couvre 3 (n° 1405).
        var ship = Ship(0, "cruiser.ref1", 0, Hex.Zero, facing: 1);
        var launcher = ship.Components.First(m => m.Weapon?.Family == WeaponFamily.Launcher && m.Mount == Mount.Flank);
        int[] flank = launcher.Sector == Sector.Starboard ? [2, 3] : [5, 0];
        int[] other = launcher.Sector == Sector.Starboard ? [5, 0] : [2, 3];
        Assert.All(flank, f => Assert.True(Fire.InArc(ship, launcher, Hex.Directions[f] * 30)));
        Assert.False(Fire.InArc(ship, launcher, Hex.Directions[1] * 30));
        Assert.False(Fire.InArc(ship, launcher, Hex.Directions[4] * 30));
        var chase = ship.Components.First(m => m.Weapon?.Family == WeaponFamily.Launcher && m.Mount == Mount.Chase);
        var ahead = Enumerable.Range(0, Hex.Faces).Where(f => Fire.InArc(ship, chase, Hex.Directions[f] * 30)).ToList();
        Assert.Equal([0, 1, 2], ahead);
        Assert.False(Fire.InArc(ship, launcher, Hex.Directions[other[0]] * 30 + Hex.Directions[other[1]] * 30));

        var gun = ship.Components.FirstOrDefault(m => m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank);
        if (gun is not null) Assert.False(Fire.InArc(ship, gun, Hex.Directions[1] * 30));

        // Station : le lanceur couvre les 2 faces de son flanc (n° 1367, 1692).
        var fort = Ship(1, "fort.ref1", 0, Hex.Zero);
        var battery = fort.Components.First(m => m.Weapon?.Family == WeaponFamily.Launcher && m.Sector == Sector.Bow);
        var covered = Enumerable.Range(0, Hex.Faces).Where(f => Fire.InArc(fort, battery, Hex.Directions[f] * 30)).ToList();
        Assert.Equal([0, 5], covered);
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
        var origins = new Dictionary<int, Hex>();
        for (int i = 0; i < 12; i++)
        {
            rules.Step(state, [], journal);
            foreach (var salvo in state.Swarms.Where(s => s.IsMissile))
            {
                // N° 1693 : la salve garde pour origine son point de lancement, d'où elle frappe la face tournée vers lui.
                if (!origins.TryAdd(salvo.Id.Value, salvo.CameFrom)) Assert.Equal(origins[salvo.Id.Value], salvo.CameFrom);
                Assert.Equal(salvo.Side == a.Side ? a.Hex : b.Hex, salvo.CameFrom);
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
    public void Strike_parasites_attack_the_bow_or_the_stern_of_their_target()
    {
        // N° 1693 : le parasite choisit sa face d'attaque, proue ou poupe, sans déflecteur (n° 1360). La cible présente
        // son flanc au porteur : une frappe en ligne droite toucherait un flanc.
        var carrier = Ship(0, "carrier.ref2", 0, Hex.Zero);
        var prey = Ship(1, "patrol.ref2", 1, new Hex(60, 0), facing: 2);
        var state = new BattleState { Seed = 2, Ships = [carrier, prey] };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        rules.Step(state, [new LaunchParasites(carrier.Id, "bomber.mk1", 2, ParasiteMission.Strike, prey.Id.Value)], journal);
        var sectors = new List<Sector>();
        for (int i = 0; i < 40 && prey.Status == ShipStatus.Active; i++)
        {
            int before = journal.Events.Count;
            rules.Step(state, [], journal);
            foreach (var e in journal.Events.Skip(before).Where(e => e.Type == "ParasiteHit"))
            {
                var swarm = state.Swarms.First(s => s.Id.Value == (int)e.Values[0]);
                sectors.Add(HexArcs.ExposedSector(prey.Hex, prey.Facing, swarm.Hex));
            }
        }
        Assert.NotEmpty(sectors);
        Assert.All(sectors, s => Assert.True(s is Sector.Bow or Sector.Stern, $"secteur touché : {s}"));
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

/// <summary>Arc par module (n° 1405) et arc des senseurs (n° 1406).</summary>
public class ModuleArcTests
{
    [Theory]
    [InlineData(1, new[] { 0 })]
    [InlineData(3, new[] { 0, 1, 5 })]
    [InlineData(6, new[] { 0, 1, 2, 3, 4, 5 })]
    public void An_axis_arc_opens_from_the_bow(int width, int[] faces)
    {
        int mask = HexArcs.CoveredFaces(0, Sector.Bow, null, station: false, new ArcSize(width, 0));
        Assert.Equal(faces, Enumerable.Range(0, 6).Where(f => (mask & (1 << f)) != 0));
    }

    [Fact]
    public void A_flank_arc_takes_its_two_faces_then_opens_forward_and_follows_the_facing()
    {
        int Faces(int facing, Sector sector, int width)
            => HexArcs.CoveredFaces(facing, sector, Mount.Flank, station: false, new ArcSize(0, width));
        Assert.Equal(0b000110, Faces(0, Sector.Starboard, 2));
        Assert.Equal(0b000111, Faces(0, Sector.Starboard, 3));
        Assert.Equal(0b110001, Faces(0, Sector.Port, 3));
        Assert.Equal(0b001100, Faces(1, Sector.Starboard, 2));
        // Une arme en retraite s'ouvre depuis la poupe, quel que soit son secteur.
        Assert.Equal(0b001000, HexArcs.CoveredFaces(0, Sector.Stern, Mount.Retreat, false, ArcSizes.Direct));
    }

    [Fact]
    public void A_sensor_only_sees_through_its_arc()
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "patrol.ref2", Vec2.Zero, Hex.FaceAngle(1));
        foreach (var m in ship.Components) m.Powered = true;
        // Senseurs de proue et de poupe, 3 faces chacun : le patrouilleur voit tout autour, chaque face par un seul senseur.
        Assert.All(Enumerable.Range(0, 6), f => Assert.Equal(Detection.SensorStrength(ship) / 2, Detection.SensorStrength(ship, Hex.Directions[f] * 50)));
        // Sans son senseur de poupe, il est aveugle sur l'arrière et voit encore devant.
        foreach (var m in ship.Components.Where(m => m.Sector == Sector.Stern && m.Def.EffectsOf<Sensor>().Any())) m.Powered = false;
        Assert.Equal(0, Detection.SensorStrength(ship, Hex.Directions[4] * 50));
        Assert.True(Detection.SensorStrength(ship, Hex.Directions[1] * 50) > 0);
        // Contact : le même hexagone est dans tous les arcs.
        Assert.Equal(Detection.SensorStrength(ship), Detection.SensorStrength(ship, ship.Hex));
    }

    [Fact]
    public void A_sensor_arc_from_data_overrides_the_starting_arc()
    {
        const string json = """
        { "components": [ { "id": "s", "volume": 1, "mass": 1, "crew": 0, "points": 1,
            "effects": [ { "kind": "Sensor", "strength": 1.0, "energy": 1, "arc": { "axis": 1, "flank": 5 } } ] } ] }
        """;
        var sensor = CatalogLoader.LoadComponents(json)["s"].EffectsOf<Sensor>().Single();
        Assert.Equal(new ArcSize(1, 5), sensor.Arc);
    }
}
