namespace SpaceOpera.Tests;

using SpaceOpera.Core.Geometry;

/// <summary>Plateau du système et portes d'arête (n° 1382, 1389, 1390).</summary>
public class SystemBoardTests
{
    private static readonly SystemBoard Board = new();

    [Fact]
    public void Rows_hold_fifteen_and_sixteen_cells_and_the_board_points_up()
    {
        // A = 7,5 : la rangée du centre a 15 cases, la suivante 16 ; un seul hexagone au sommet du haut et du bas.
        Assert.Equal(15, Board.Cells.Count(c => c.R == 0));
        Assert.Equal(16, Board.Cells.Count(c => c.R == 1));
        Assert.Equal(16, Board.Cells.Count(c => c.R == -1));
        Assert.Equal(10, Board.Cells.Max(c => c.R));
        Assert.Equal(new Hex(-5, 10), Assert.Single(Board.Cells, c => c.R == 10));
        Assert.Equal(new Hex(5, -10), Assert.Single(Board.Cells, c => c.R == -10));
    }

    [Fact]
    public void The_board_keeps_the_cells_within_seven_and_a_half_widths_on_the_three_axes()
    {
        double limit = SystemBoard.DefaultLimit / 2.0 + 1e-9;
        for (int r = -20; r <= 20; r++)
            for (int q = -20; q <= 20; q++)
            {
                var p = new Hex(q, r).ToPlane();
                bool inside = new[] { 0.0, 60, 120 }.All(deg =>
                    Math.Abs(p.X * Math.Cos(deg * Math.PI / 180) + p.Y * Math.Sin(deg * Math.PI / 180)) <= limit);
                Assert.Equal(inside, Board.Contains(new Hex(q, r)));
            }
    }

    [Fact]
    public void The_board_is_the_same_seen_from_its_six_faces()
    {
        var cells = Board.Cells.ToHashSet();
        Assert.Equal(cells.Count, Board.Cells.Count);
        Assert.All(Board.Cells, c => Assert.Contains(c.Rotate(1), cells));
        for (int face = 0; face < Hex.Faces; face++)
            Assert.Equal(Board.Gate(0).Select(c => c.Rotate(face)), Board.Gate(face));
    }

    [Fact]
    public void Each_edge_is_a_whole_gate_facing_its_galactic_neighbor()
    {
        var rim = Board.Cells.Where(Board.IsRim).ToHashSet();
        var gated = new HashSet<Hex>();
        for (int face = 0; face < Hex.Faces; face++)
        {
            var gate = Board.Gate(face);
            Assert.NotEmpty(gate);
            // Chaque case de la porte donne sur le dehors par la face de la porte, et regarde ce voisin.
            Assert.All(gate, c => Assert.False(Board.Contains(c.Neighbor(face))));
            Assert.All(gate, c => Assert.Contains(face, Hex.Zero.FacesToward(c)));
            // L'arête est d'un seul tenant, d'un coin à l'autre, dans le sens horaire.
            Assert.All(gate.Zip(gate.Skip(1)), p => Assert.Equal(1, p.First.DistanceTo(p.Second)));
            Assert.Equal(gate[^1], Board.Gate(face + 1)[0]);
            gated.UnionWith(gate);
        }
        // Les six portes couvrent tout le pourtour.
        Assert.Equal(rim, gated);
    }

    [Fact]
    public void A_corner_cell_belongs_to_both_gates()
    {
        var corners = Board.Cells.Where(c => Board.GatesOf(c).Count == 2).ToList();
        Assert.Equal(6, corners.Count);
        Assert.Contains(new Hex(5, -10), corners);
        Assert.Equal([5, 0], Board.GatesOf(new Hex(5, -10)).OrderByDescending(f => f));
        Assert.Empty(Board.GatesOf(Hex.Zero));
        Assert.Empty(Board.GatesOf(new Hex(40, 0)));
        Assert.All(Board.Cells.Where(c => !Board.IsRim(c)), c => Assert.Empty(Board.GatesOf(c)));
    }

    [Fact]
    public void The_limit_is_a_starting_value()
    {
        var small = new SystemBoard(3);
        Assert.Equal(3, small.Cells.Count(c => c.R == 0));
        Assert.Equal(4, small.Cells.Count(c => c.R == 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SystemBoard(0));
    }
}

/// <summary>Unité universelle de distance (n° 1679, 1680).</summary>
public class UniversalDistanceTests
{
    [Fact]
    public void A_board_cell_is_500_battle_cells()
    {
        Assert.Equal(500, SpaceOpera.Core.Geometry.SystemBoard.BattleCellsPerCell);
        var a = new SpaceOpera.Core.Geometry.Hex(0, 0);
        Assert.Equal(1500, SpaceOpera.Core.Geometry.SystemBoard.BattleDistance(a, new SpaceOpera.Core.Geometry.Hex(3, 0)));
    }

    [Fact]
    public void Default_board_diameter_is_measured_in_battle_cells()
    {
        // Le plateau par défaut (A = 7,5) a des rangées de 15 et 16 cases, mais 20 cases d'un coin à l'autre en
        // distance hexagonale : 10 000 cases de bataille de coin à coin (le n° 1680 compte 17 cases, soit 8 500).
        var board = new SpaceOpera.Core.Geometry.SystemBoard();
        Assert.Equal(20, board.Diameter);
        Assert.Equal(10_000, board.Diameter * SpaceOpera.Core.Geometry.SystemBoard.BattleCellsPerCell);
    }
}
