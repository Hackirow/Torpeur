namespace SpaceOpera.Tests;

using SpaceOpera.Data;

/// <summary>Les valeurs dérivées retrouvent celles du catalogue (tests dorés, calc.py puis redondance n° 656).</summary>
public class DesignStatsTests
{
    [Theory]
    //          modèle            masse  accél  prod  dem  1 flanc  équip  capacité  points
    [InlineData("patrol.ref1",     42,   0.48,   48,  29,  24,      33,    40,       91)]
    [InlineData("patrol.ref2",     42,   0.48,   48,  30,  24,      30,    30,       92)]
    [InlineData("escort.ref1",     58,   0.52,   48,  34,  28,      38,    70,      121)]
    [InlineData("cruiser.ref1",   121,   0.50,   72,  63,  50,      71,    80,      231)]
    [InlineData("carrier.ref1",   117,   0.68,   72,  67,  63,      89,   110,      255)]
    [InlineData("carrier.ref2",   121,   0.66,   72,  60,  58,      80,    80,      243)]
    [InlineData("battleship.ref1",255,   0.47,  120, 116,  92,     142,   160,      460)]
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
        Assert.Equal(773, s.Upkeep, 1.0);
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
