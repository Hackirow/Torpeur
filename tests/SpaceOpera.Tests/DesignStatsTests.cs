namespace SpaceOpera.Tests;

using SpaceOpera.Data;

/// <summary>Les valeurs dérivées retrouvent celles du catalogue (tests dorés, calc.py puis redondance n° 656).</summary>
public class DesignStatsTests
{
    [Theory]
    //          modèle            masse  accél  prod  dem  1 flanc  équip  capacité  points
    [InlineData("patrol.ref1", 420.0, 0.48, 480, 270, 220, 31, 40, 86)]
    [InlineData("patrol.ref2", 420.0, 0.48, 480, 280, 220, 28, 30, 87)]
    [InlineData("escort.ref1", 592.0, 0.51, 480, 360, 300, 39, 70, 122)]
    [InlineData("cruiser.ref1", 1260.0, 0.48, 720, 620, 510, 76, 80, 237)]
    [InlineData("carrier.ref1", 1144.0, 0.7, 720, 640, 600, 86, 110, 246 + 24 * DesignStats.EmbarkedPointsPerPlace)]
    [InlineData("carrier.ref2", 1176.0, 0.68, 720, 570, 550, 77, 80, 234 + 20 * DesignStats.EmbarkedPointsPerPlace)]
    [InlineData("battleship.ref1", 2522.0, 0.48, 1200, 1130, 900, 139, 160, 449)]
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
        Assert.Equal(762, s.Upkeep, 1.0);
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
                ? kv.Value with { Components = [.. stern.Components.Where(p => p.ComponentId != "reactor.mk1")] } : kv.Value),
        };
        Assert.Contains("réacteurs", Redundancy.Shortfalls(thinned, TestData.Catalog));
    }
}
