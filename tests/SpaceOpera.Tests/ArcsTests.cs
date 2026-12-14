namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>Quatre arcs de 90° bornés par les diagonales de la proue (n° 291).</summary>
public class ArcsTests
{
    [Theory]
    [InlineData(0, Sector.Bow)]
    [InlineData(44.9, Sector.Bow)]
    [InlineData(-44.9, Sector.Bow)]
    [InlineData(90, Sector.Port)]
    [InlineData(-90, Sector.Starboard)]
    [InlineData(135.1, Sector.Stern)]
    [InlineData(180, Sector.Stern)]
    [InlineData(-135.1, Sector.Stern)]
    public void Threat_bearing_selects_sector(double bearingDegrees, Sector expected)
    {
        double rad = bearingDegrees * Math.PI / 180;
        var threat = new Vec2(Math.Cos(rad) * 100, Math.Sin(rad) * 100);
        Assert.Equal(expected, Arcs.ExposedSector(Vec2.Zero, heading: 0, rolled: false, threat));
    }

    [Theory]
    [InlineData(1, 1, Sector.Port)]
    [InlineData(1, -1, Sector.Starboard)]
    [InlineData(-1, 1, Sector.Port)]
    [InlineData(-1, -1, Sector.Starboard)]
    public void Diagonal_belongs_to_the_flank(double x, double y, Sector expected)
        => Assert.Equal(expected, Arcs.ExposedSector(Vec2.Zero, 0, false, new Vec2(x * 100, y * 100)));

    [Fact]
    public void Rolling_swaps_port_and_starboard()
    {
        var left = new Vec2(0, 100);
        Assert.Equal(Sector.Port, Arcs.ExposedSector(Vec2.Zero, 0, false, left));
        Assert.Equal(Sector.Starboard, Arcs.ExposedSector(Vec2.Zero, 0, true, left));
    }

    [Fact]
    public void Heading_rotates_the_arcs()
    {
        var ahead = new Vec2(0, 100);
        Assert.Equal(Sector.Bow, Arcs.ExposedSector(Vec2.Zero, Math.PI / 2, false, ahead));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(22, null)]
    [InlineData(-22, null)]
    [InlineData(23, Sector.Port)]
    [InlineData(40, Sector.Port)]
    [InlineData(90, Sector.Port)]
    [InlineData(157, Sector.Port)]
    [InlineData(158, null)]
    [InlineData(180, null)]
    [InlineData(-40, Sector.Starboard)]
    [InlineData(-157, Sector.Starboard)]
    public void Flank_deflector_covers_135_degrees_by_arrival_angle(double bearingDegrees, Sector? expected)
    {
        // n° 1052 : un tir à 40° de la proue frappe la proue (n° 291) mais le déflecteur bâbord l'absorbe.
        double rad = bearingDegrees * Math.PI / 180;
        var threat = new Vec2(Math.Cos(rad) * 100, Math.Sin(rad) * 100);
        Assert.Equal(expected, Arcs.ShieldSide(Vec2.Zero, heading: 0, rolled: false, threat));
    }

    [Fact]
    public void Rolled_ship_swaps_the_deflector_flank()
        => Assert.Equal(Sector.Starboard, Arcs.ShieldSide(Vec2.Zero, 0, true, new Vec2(50, 100)));
}
