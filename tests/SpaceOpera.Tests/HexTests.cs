namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>Grille hexagonale du combat naval (n° 1356 à 1363) : coordonnées, distance, faces et secteurs.</summary>
public class HexTests
{
    [Fact]
    public void Six_neighbors_are_at_distance_one_in_the_order_of_the_faces()
    {
        var neighbors = Hex.Zero.Neighbors().ToArray();
        Assert.Equal(6, neighbors.Distinct().Count());
        Assert.All(neighbors, n => Assert.Equal(1, Hex.Zero.DistanceTo(n)));
        // 0 nord-est, 1 est, 2 sud-est, 3 sud-ouest, 4 ouest, 5 nord-ouest ; r croît vers le bas.
        Assert.Equal(new Hex(1, -1), neighbors[0]);
        Assert.Equal(new Hex(1, 0), neighbors[1]);
        Assert.Equal(new Hex(0, 1), neighbors[2]);
        Assert.Equal(new Hex(-1, 1), neighbors[3]);
        Assert.Equal(new Hex(-1, 0), neighbors[4]);
        Assert.Equal(new Hex(0, -1), neighbors[5]);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(3, 0, 3)]
    [InlineData(3, -3, 3)]
    [InlineData(2, 2, 4)]
    [InlineData(-5, 2, 5)]
    public void Distance_has_no_diagonal(int q, int r, int expected)
    {
        Assert.Equal(expected, new Hex(q, r).Length);
        Assert.Equal(expected, new Hex(7, -4).DistanceTo(new Hex(7 + q, -4 + r)));
    }

    [Fact]
    public void A_ring_holds_six_hexes_per_step_of_radius_all_at_that_distance()
    {
        var center = new Hex(2, -1);
        Assert.Equal([center], center.Ring(0));
        for (int radius = 1; radius <= 4; radius++)
        {
            var ring = center.Ring(radius).ToArray();
            Assert.Equal(6 * radius, ring.Distinct().Count());
            Assert.All(ring, h => Assert.Equal(radius, center.DistanceTo(h)));
        }
    }

    [Fact]
    public void Rotating_by_one_sixth_moves_each_face_to_the_next()
    {
        for (int face = 0; face < Hex.Faces; face++)
            Assert.Equal(Hex.Directions[(face + 1) % 6], Hex.Directions[face].Rotate(1));
        var v = new Hex(3, -5);
        Assert.Equal(v, v.Rotate(6));
        Assert.Equal(v * -1, v.Rotate(3));
        Assert.Equal(v, v.Rotate(2).Rotate(-2));
    }

    [Fact]
    public void Offset_coordinates_shift_odd_rows_to_the_right()
    {
        Assert.Equal((0, 0), new Hex(0, 0).ToOffset());
        Assert.Equal((0, 1), new Hex(0, 1).ToOffset());
        Assert.Equal((0, 2), new Hex(-1, 2).ToOffset());
        // Sur une ligne impaire, le voisin nord-est garde la colonne + 1 ; sur une ligne paire, la même colonne.
        Assert.Equal((1, 0), Hex.FromOffset(0, 1).Neighbor(0).ToOffset());
        Assert.Equal((0, 1), Hex.FromOffset(0, 2).Neighbor(0).ToOffset());
        for (int row = -3; row <= 3; row++)
            for (int column = -3; column <= 3; column++)
                Assert.Equal((column, row), Hex.FromOffset(column, row).ToOffset());
    }

    [Fact]
    public void Plane_centers_of_neighbors_are_one_width_apart()
    {
        var origin = new Hex(4, -2).ToPlane();
        foreach (var n in new Hex(4, -2).Neighbors())
            Assert.Equal(1.0, (n.ToPlane() - origin).Length, 9);
        // L'est est à droite, le sud-est en bas à droite (y vers le bas).
        Assert.True(Hex.Directions[1].ToPlane().X > 0 && Hex.Directions[1].ToPlane().Y == 0);
        Assert.True(Hex.Directions[2].ToPlane().X > 0 && Hex.Directions[2].ToPlane().Y > 0);
    }

    [Fact]
    public void A_target_faces_one_face_or_two_on_a_boundary()
    {
        for (int face = 0; face < Hex.Faces; face++)
        {
            Assert.Equal([face], Hex.Zero.FacesToward(Hex.Directions[face] * 5));
            // Un pas de côté ne change pas la face ; la limite est à mi-chemin entre deux faces.
            Assert.Equal([face], Hex.Zero.FacesToward(Hex.Directions[face] * 5 + Hex.Directions[(face + 1) % 6]));
            var boundary = Hex.Directions[face] * 2 + Hex.Directions[(face + 1) % 6] * 2;
            Assert.Equal(new[] { face, (face + 1) % 6 }.Order(), Hex.Zero.FacesToward(boundary).Order());
        }
        Assert.Empty(new Hex(3, 3).FacesToward(new Hex(3, 3)));
    }

    [Theory]
    [InlineData(0, Sector.Bow)]
    [InlineData(1, Sector.Starboard)]
    [InlineData(2, Sector.Starboard)]
    [InlineData(3, Sector.Stern)]
    [InlineData(4, Sector.Port)]
    [InlineData(5, Sector.Port)]
    public void Bow_and_stern_take_one_face_each_flank_two(int relativeFace, Sector expected)
    {
        for (int facing = 0; facing < Hex.Faces; facing++)
        {
            var threat = Hex.Directions[(facing + relativeFace) % 6] * 10;
            Assert.Equal(expected, HexArcs.ExposedSector(Hex.Zero, facing, rolled: false, threat));
        }
    }

    [Fact]
    public void A_boundary_belongs_to_the_flank()
    {
        const int facing = 1;
        Hex Boundary(int a, int b) => Hex.Directions[(facing + a) % 6] * 3 + Hex.Directions[(facing + b) % 6] * 3;
        Assert.Equal(Sector.Starboard, HexArcs.ExposedSector(Hex.Zero, facing, false, Boundary(0, 1)));
        Assert.Equal(Sector.Starboard, HexArcs.ExposedSector(Hex.Zero, facing, false, Boundary(2, 3)));
        Assert.Equal(Sector.Port, HexArcs.ExposedSector(Hex.Zero, facing, false, Boundary(3, 4)));
        Assert.Equal(Sector.Port, HexArcs.ExposedSector(Hex.Zero, facing, false, Boundary(5, 0)));
    }

    [Fact]
    public void Rolling_swaps_port_and_starboard()
    {
        var right = Hex.Directions[1] * 4;
        Assert.Equal(Sector.Starboard, HexArcs.ExposedSector(Hex.Zero, 0, false, right));
        Assert.Equal(Sector.Port, HexArcs.ExposedSector(Hex.Zero, 0, true, right));
        Assert.Equal(Sector.Starboard, HexArcs.ExposedSector(Hex.Zero, 0, false, Hex.Zero));
        Assert.Equal(Sector.Port, HexArcs.ExposedSector(Hex.Zero, 0, true, Hex.Zero));
    }

    [Fact]
    public void Deflectors_cover_the_flanks_and_leave_bow_and_stern_bare()
    {
        Assert.Null(HexArcs.ShieldSide(Hex.Zero, 0, false, Hex.Directions[0] * 6));
        Assert.Null(HexArcs.ShieldSide(Hex.Zero, 0, false, Hex.Directions[3] * 6));
        Assert.Equal(Sector.Starboard, HexArcs.ShieldSide(Hex.Zero, 0, false, Hex.Directions[2] * 6));
        Assert.Equal(Sector.Port, HexArcs.ShieldSide(Hex.Zero, 0, false, Hex.Directions[5] * 6));
        // La limite entre la proue et le flanc est couverte.
        Assert.Equal(Sector.Starboard, HexArcs.ShieldSide(Hex.Zero, 0, false, Hex.Directions[0] * 2 + Hex.Directions[1] * 2));
    }

    [Fact]
    public void A_three_face_arc_covers_the_center_face_and_its_two_neighbors()
    {
        for (int relative = 0; relative < Hex.Faces; relative++)
        {
            var target = Hex.Directions[(2 + relative) % 6] * 7;
            Assert.Equal(relative is 0 or 1 or 5, HexArcs.InArc(Hex.Zero, center: 2, width: 3, target));
            Assert.Equal(relative == 0, HexArcs.InArc(Hex.Zero, center: 2, width: 1, target));
        }
        // La limite de l'arc est dedans ; le même hexagone aussi.
        Assert.True(HexArcs.InArc(Hex.Zero, 2, 1, Hex.Directions[2] * 2 + Hex.Directions[3] * 2));
        Assert.True(HexArcs.InArc(Hex.Zero, 2, 1, Hex.Zero));
    }
}
