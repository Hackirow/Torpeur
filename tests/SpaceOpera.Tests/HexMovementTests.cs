namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Mouvement en vecteurs hexagonaux (n° 1356, 1361) : position, vitesse et cap du vaisseau sur la grille.</summary>
public class HexMovementTests
{
    private static ShipState Ship(string design = "escort.ref1")
        => ShipBuilder.Create(TestData.Catalog, 0, 0, 0, design, Vec2.Zero, 0);

    private static BattleState State(ShipState ship) => new() { Seed = 1, Ships = [ship] };

    [Fact]
    public void A_ship_sits_on_a_hex_and_looks_at_a_face()
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "escort.ref1", new Hex(4, -7).ToPlane(), Hex.FaceAngle(3));
        Assert.Equal(new Hex(4, -7), ship.Hex);
        Assert.Equal(3, ship.Facing);
        Assert.Equal(Hex.Zero, ship.Speed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Rotation_is_free_between_the_six_faces_and_keeps_the_vector(int face)
    {
        var ship = Ship();
        ship.Speed = new Hex(2, -1);
        new BattleRules().Step(State(ship), [new SetThrust(ship.Id, 0, Hex.FaceAngle(face))], new BattleJournal());
        Assert.Equal(face, ship.Facing);
        Assert.Equal(new Hex(2, -1), ship.Speed);
        Assert.Equal(new Hex(2, -1), ship.Hex);
    }

    [Fact]
    public void Thrust_adds_whole_hexes_along_the_bow_and_carries_the_remainder()
    {
        // Poussée en centièmes d'hexagone : la part entière change le vecteur, le reste est reporté (Retenu CODE).
        var ship = Ship();
        var state = State(ship);
        var rules = new BattleRules();
        var order = new SetThrust(ship.Id, 1, Hex.FaceAngle(2));
        rules.Step(state, [order], new BattleJournal());
        int perImpulse = (int)Math.Round(ship.Thrust / ship.Mass * BattleRules.ThrustCreditPerHex);
        Assert.InRange(perImpulse, 1, BattleRules.ThrustCreditPerHex - 1);
        Assert.Equal(Hex.Zero, ship.Speed);
        Assert.Equal(perImpulse, ship.ThrustCredit);

        for (int i = 1; i < 10; i++) rules.Step(state, [order], new BattleJournal());
        int gained = 10 * perImpulse / BattleRules.ThrustCreditPerHex;
        Assert.Equal(Hex.Directions[2] * gained, ship.Speed);
        Assert.Equal(10 * perImpulse - gained * BattleRules.ThrustCreditPerHex, ship.ThrustCredit);
        // Toute la course tient sur la droite de la face 2 : la poussée ne dévie jamais de l'axe de la proue (n° 787).
        Assert.Equal(ship.Hex.Length, ship.Hex.R);
        Assert.Equal(0, ship.Hex.Q);
    }

    [Fact]
    public void Braking_needs_the_stern_turned_to_the_course()
    {
        var ship = Ship();
        var state = State(ship);
        var rules = new BattleRules();
        while (ship.Speed.Length < 2) rules.Step(state, [new SetThrust(ship.Id, 1, Hex.FaceAngle(1))], new BattleJournal());
        // Retourné vers la face opposée, le vaisseau garde d'abord son vecteur, puis le réduit hexagone par hexagone.
        for (int i = 0; i < 40 && ship.Speed != Hex.Zero; i++)
        {
            int before = ship.Speed.Length;
            rules.Step(state, [new SetThrust(ship.Id, 1, Hex.FaceAngle(4))], new BattleJournal());
            Assert.InRange(ship.Speed.Length, before - 1, before);
        }
        Assert.Equal(Hex.Zero, ship.Speed);
    }

    [Fact]
    public void Movement_is_journaled_in_hexes()
    {
        var ship = Ship();
        ship.Speed = new Hex(1, 2);
        var journal = new BattleJournal();
        new BattleRules().Step(State(ship), [], journal);
        var moved = Assert.Single(journal.Events, e => e.Type == "Moved");
        Assert.Equal([1.0, 2.0, 1.0, 2.0, 1.0], moved.Values.Select(v => (double)v));
    }
}
