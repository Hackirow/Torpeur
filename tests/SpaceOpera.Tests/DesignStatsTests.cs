namespace SpaceOpera.Tests;

using SpaceOpera.Data;

/// <summary>Les valeurs dérivées retrouvent celles du catalogue (tests dorés, calc.py puis redondance n° 656).</summary>
public class DesignStatsTests
{
    [Theory]
    //          modèle            masse  accél  prod  dem  1 flanc  équip  capacité  points
    [InlineData("patrol.ref1",     40,   0.50,   48,  29,  24,      32,    40,       85)]
    [InlineData("patrol.ref2",     40,   0.50,   48,  30,  24,      29,    30,       86)]
    [InlineData("escort.ref1",     56,   0.54,   48,  34,  28,      37,    70,      112)]
    [InlineData("cruiser.ref1",   119,   0.51,   72,  63,  50,      70,    80,      219)]
    [InlineData("carrier.ref1",   115,   0.70,   72,  65,  61,      85,   110,      226)]
    [InlineData("carrier.ref2",   119,   0.67,   72,  58,  56,      77,    80,      213)]
    [InlineData("battleship.ref1",253,   0.48,  120, 116,  92,     141,   160,      443)]
    public void Reference_hulls_match_catalogue(string id, double mass, double accel, int prod, int demand,
        int oneFlank, int crew, int capacity, double points)
    {
        var s = DesignStats.Compute(TestData.Catalog.Designs[id], TestData.Catalog);
        Assert.Equal(mass, s.Mass, 0.5);
        Assert.Equal(accel, s.Acceleration, 0.01);
        Assert.Equal(prod, s.EnergyProduced);
        Assert.Equal(demand, s.EnergyDemand);
        Assert.Equal(oneFlank, s.EnergyDemandOneFlank);
        Assert.Equal(crew, s.Crew);
        Assert.Equal(capacity, s.CommandCapacity);
        Assert.Equal(points, s.Points, 0.5);
    }

    [Fact]
    public void Upkeep_is_mass_to_the_power_1_2()
    {
        var s = DesignStats.Compute(TestData.Catalog.Designs["battleship.ref1"], TestData.Catalog);
        Assert.Equal(764, s.Upkeep, 1.0);
    }

    [Fact]
    public void Light_bridge_counts_in_command_capacity()
    {
        // calc.py affichait 0 : le pont léger n'y était pas compté.
        var s = DesignStats.Compute(TestData.Catalog.Designs["patrol.ref2"], TestData.Catalog);
        Assert.Equal(30, s.CommandCapacity);
    }

    [Fact]
    public void Reference_military_hulls_are_redundant()
    {
        foreach (var design in TestData.Catalog.Designs.Values.Where(d => Redundancy.IsMilitary(d.Hull)))
            Assert.Empty(Redundancy.Shortfalls(design, TestData.Catalog));
    }

    [Fact]
    public void Single_reactor_hull_is_flagged()
    {
        var cruiser = TestData.Catalog.Designs["cruiser.ref1"];
        var stern = cruiser.Sectors[Core.Definitions.Sector.Stern];
        var thinned = cruiser with
        {
            Sectors = cruiser.Sectors.ToDictionary(kv => kv.Key, kv => kv.Key == Core.Definitions.Sector.Stern
                ? kv.Value with { Modules = [.. stern.Modules.Where(p => p.ModuleId != "reactor.mk1")] } : kv.Value),
        };
        Assert.Contains("réacteurs", Redundancy.Shortfalls(thinned, TestData.Catalog));
    }
}
