namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Stacks (n° 1362) : pions d'un même camp dans un même hexagone, de même orientation.</summary>
public class StackTests
{
    private static ShipState Ship(int id, int side, Hex hex, int face, string design = "escort.ref1")
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, hex.ToPlane(), Hex.FaceAngle(face));

    [Fact]
    public void A_ship_entering_a_stack_takes_the_face_of_the_ships_already_there()
    {
        var holder = Ship(0, 0, new Hex(2, 0), 4);
        var comer = Ship(1, 0, Hex.Zero, 1);
        comer.Speed = new Hex(2, 0);
        var journal = new BattleJournal();
        new BattleRules().Step(new BattleState { Seed = 1, Ships = [holder, comer] }, [], journal);
        Assert.Equal(holder.Hex, comer.Hex);
        Assert.Equal(4, comer.Facing);
        Assert.Equal(4, holder.Facing);
        // Le vecteur reste propre au pion.
        Assert.Equal(new Hex(2, 0), comer.Speed);
        var aligned = Assert.Single(journal.Events, e => e.Type == "StackAligned");
        Assert.Equal(1, aligned.Source);
        Assert.Equal(0, aligned.Target);
    }

    [Fact]
    public void Ships_arriving_together_align_on_the_smallest_id_and_enemies_do_not_stack()
    {
        var a = Ship(3, 0, new Hex(-1, 0), 1);
        var b = Ship(5, 0, new Hex(1, 0), 4);
        var enemy = Ship(4, 1, new Hex(0, 1), 0);
        a.Speed = new Hex(1, 0);
        b.Speed = new Hex(-1, 0);
        enemy.Speed = new Hex(0, -1);
        new BattleRules().Step(new BattleState { Seed = 1, Ships = [a, b, enemy] }, [], new BattleJournal());
        Assert.Equal(Hex.Zero, a.Hex);
        Assert.Equal(Hex.Zero, b.Hex);
        Assert.Equal(Hex.Zero, enemy.Hex);
        Assert.Equal(1, b.Facing);
        Assert.Equal(0, enemy.Facing);
        var stack = Assert.Single(Stacks.Of([a, b, enemy]));
        Assert.Equal([a, b], stack);
    }

    [Fact]
    public void Stations_and_lost_ships_stay_out_of_stacks()
    {
        var station = Ship(0, 0, Hex.Zero, 5, "bastion.ref1");
        var ship = Ship(1, 0, Hex.Zero, 2);
        var wreck = Ship(2, 0, Hex.Zero, 0);
        wreck.Status = ShipStatus.Wreck;
        Assert.Empty(Stacks.Of([station, ship, wreck]));
        new BattleRules().Step(new BattleState { Seed = 1, Ships = [station, ship, wreck] }, [], new BattleJournal());
        Assert.Equal(2, ship.Facing);
    }
}
