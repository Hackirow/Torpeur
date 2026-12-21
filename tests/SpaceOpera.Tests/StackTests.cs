namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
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

/// <summary>Cible dans un stack (n° 1412).</summary>
public class StackTargetTests
{
    private static ShipState Ship(int id, int side, Hex hex, string design = "escort.ref1")
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, hex.ToPlane(), Hex.FaceAngle(1));

    private static (BattleState State, ShipState Shooter, ShipState Target, ContactTable Table) Setup(bool detectOthers, params string[] stack)
        => SetupFrom(new Hex(-30, 0), detectOthers, stack);

    private static (BattleState State, ShipState Shooter, ShipState Target, ContactTable Table) SetupFrom(Hex from, bool detectOthers, params string[] stack)
    {
        var shooter = Ship(0, 0, from);
        var ships = new List<ShipState> { shooter };
        for (int i = 0; i < stack.Length; i++) ships.Add(Ship(10 + i, 1, Hex.Zero, stack[i]));
        var state = new BattleState { Seed = 3, Ships = ships };
        foreach (var m in shooter.Components) m.Powered = true;
        foreach (var s in ships.Skip(1)) s.EnergySpent = 100;
        Detection.Apply(state, ships, new BattleJournal());
        var table = state.ContactsOf(shooter.Side);
        foreach (var s in ships.Skip(1))
        {
            var c = table.Find(s.Id.Value)!;
            c.Level = s.Id.Value == 10 || detectOthers ? ContactLevel.Identified : ContactLevel.None;
        }
        return (state, shooter, ships[1], table);
    }

    private static Dictionary<int, int> Tally(BattleState state, ShipState shooter, ShipState target, ContactTable table, int shots)
    {
        var tally = new Dictionary<int, int>();
        var contact = table.Find(target.Id.Value)!;
        for (int shot = 0; shot < shots; shot++)
        {
            var (ship, _) = Stacks.DrawTarget(state, shooter, target, contact, table, shot, new BattleJournal());
            tally[ship.Id.Value] = tally.GetValueOrDefault(ship.Id.Value) + 1;
        }
        return tally;
    }

    [Fact]
    public void Two_shots_in_three_stay_on_the_designated_ship_the_rest_goes_by_mass()
    {
        var (state, shooter, target, table) = Setup(true, "escort.ref1", "patrol.ref1", "battleship.ref1");
        var tally = Tally(state, shooter, target, table, 6000);
        Assert.InRange(tally[10], 3800, 4200);
        // Hors de la cible désignée, le cuirassé, plus lourd, prend plus de coups que le patrouilleur.
        Assert.True(tally[12] > tally[11]);
        double massShare = state.Ships[3].Mass / (state.Ships[2].Mass + state.Ships[3].Mass);
        Assert.InRange((double)tally[12] / (tally[11] + tally[12]), massShare - 0.05, massShare + 0.05);
    }

    [Fact]
    public void A_lone_pawn_or_an_undetected_stack_mate_is_never_drawn()
    {
        var (state, shooter, target, table) = Setup(false, "escort.ref1", "patrol.ref1");
        Assert.Equal(1000, Tally(state, shooter, target, table, 1000)[10]);
        var (lone, loneShooter, loneTarget, loneTable) = Setup(true, "escort.ref1");
        Assert.Equal(1000, Tally(lone, loneShooter, loneTarget, loneTable, 1000)[10]);
    }

    [Fact]
    public void A_diverted_shot_is_journaled_and_the_draw_is_deterministic()
    {
        var (state, shooter, target, table) = Setup(true, "escort.ref1", "patrol.ref1");
        var contact = table.Find(target.Id.Value)!;
        for (int shot = 0; shot < 50; shot++)
        {
            var journal = new BattleJournal();
            var first = Stacks.DrawTarget(state, shooter, target, contact, table, shot, journal).Ship;
            Assert.Equal(first, Stacks.DrawTarget(state, shooter, target, contact, table, shot, new BattleJournal()).Ship);
            Assert.Equal(first != target, journal.Events.Any(e => e.Type == "StackDiverted" && e.Target == first.Id.Value));
        }
    }

    [Fact]
    public void The_fill_order_starts_again_from_the_centre_after_seven_ships()
    {
        Assert.Null(Stacks.CellOf(0));
        Assert.Equal(0, Stacks.CellOf(1));
        Assert.Equal(3, Stacks.CellOf(6));
        Assert.Null(Stacks.CellOf(7));
    }

    [Fact]
    public void The_mini_map_puts_the_flagship_at_the_centre_then_fills_the_front_and_the_flanks()
    {
        var ships = Enumerable.Range(0, 8).Select(i => Ship(20 - i, 1, Hex.Zero)).ToList();
        var map = Stacks.MiniMap(ships);
        Assert.Equal([13, 14, 15, 16, 17, 18, 19, 20], map.Select(x => x.Ship.Id.Value));
        Assert.Equal([null, 0, 4, 2, 5, 1, 3, null], map.Select(x => x.Cell));
    }

    [Fact]
    public void A_ship_placed_on_the_shooter_side_of_the_mini_map_weighs_double()
    {
        // Stack au cap est (face 1) : 10 au centre, 11 au front (est), 12 au flanc bâbord (nord-ouest).
        // Le tireur vient de l'est : seule la case du front lui fait face.
        var (state, shooter, target, table) = SetupFrom(new Hex(30, 0), true, "escort.ref1", "escort.ref1", "escort.ref1");
        Assert.True(Stacks.FacesShooter(0, 1, target.Hex.FacesToward(shooter.Hex)));
        Assert.False(Stacks.FacesShooter(4, 1, target.Hex.FacesToward(shooter.Hex)));
        Assert.False(Stacks.FacesShooter(null, 1, target.Hex.FacesToward(shooter.Hex)));
        // Poids de rosace (n° 1619) : face au tireur ×2, centre ×½, autre case ×1.
        var faces = target.Hex.FacesToward(shooter.Hex);
        Assert.Equal(2, Stacks.RosaceWeight(0, 1, faces));
        Assert.Equal(1, Stacks.RosaceWeight(4, 1, faces));
        Assert.Equal(0.5, Stacks.RosaceWeight(null, 1, faces));
        var tally = Tally(state, shooter, target, table, 6000);
        Assert.InRange((double)tally[11] / (tally[11] + tally[12]), 0.62, 0.72);
        // Venu de l'ouest, face au dos vide, aucun des deux ne pèse double.
        var (west, westShooter, westTarget, westTable) = Setup(true, "escort.ref1", "escort.ref1", "escort.ref1");
        var even = Tally(west, westShooter, westTarget, westTable, 6000);
        Assert.InRange((double)even[11] / (even[11] + even[12]), 0.45, 0.55);
    }
}
