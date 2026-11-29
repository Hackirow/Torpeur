namespace SpaceOpera.Tests;

using SpaceOpera.Data;

/// <summary>Les valeurs dérivées retrouvent celles du catalogue et de calc.py (tests dorés).</summary>
public class DesignStatsTests
{
    [Theory]
    //          modèle            masse  accél  prod  dem  1 flanc  équip  capacité  points
    [InlineData("patrol.ref1",     33,   0.61,   24,  27,  22,      27,    40,       70)]
    [InlineData("patrol.ref2",     33,   0.61,   24,  28,  22,      24,    30,       71)]
    [InlineData("escort.ref1",     48,   0.62,   24,  31,  25,      30,    40,       95)]
    [InlineData("cruiser.ref1",   111,   0.54,   48,  61,  48,      65,    80,      203)]
    [InlineData("carrier.ref1",   107,   0.75,   48,  62,  58,      78,    80,      209)]
    [InlineData("carrier.ref2",   117,   0.68,   72,  56,  54,      75,    80,      207)]
    [InlineData("battleship.ref1",273,   0.44,   96, 114,  90,     136,   160,      455)]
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
        Assert.Equal(838, s.Upkeep, 1.0);
    }

    [Fact]
    public void Light_bridge_counts_in_command_capacity()
    {
        // calc.py affichait 0 : le pont léger n'y était pas compté.
        var s = DesignStats.Compute(TestData.Catalog.Designs["patrol.ref2"], TestData.Catalog);
        Assert.Equal(30, s.CommandCapacity);
    }
}
