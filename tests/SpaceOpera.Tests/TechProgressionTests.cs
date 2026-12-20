namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;

/// <summary>Progression technologique (n° 1437).</summary>
public class TechProgressionTests
{
    [Fact]
    public void Capacity_grows_and_cost_shrinks_by_five_percent_per_level()
    {
        Assert.Equal(120, TechProgression.Capacity(120, 0), 9);
        Assert.Equal(240, TechProgression.Capacity(120, 20), 9);
        Assert.Equal(126, TechProgression.Capacity(120, 1), 9);
        Assert.Equal(60, TechProgression.Cost(120, 20), 9);
        Assert.Equal(100, TechProgression.Cost(110, 2), 9);
    }

    [Fact]
    public void Levels_run_from_zero_to_twenty()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TechProgression.Capacity(1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TechProgression.Cost(1, 21));
    }
}
