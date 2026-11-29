namespace SpaceOpera.Tests;

using SpaceOpera.Core.Statistics;

public class StatisticsTests
{
    [Fact]
    public void Wilson_interval_for_600_of_1000()
    {
        var i = WinRate.Wilson(600, 1000);
        Assert.Equal(0.5693, i.Low, 0.0005);
        Assert.Equal(0.6299, i.High, 0.0005);
    }

    [Fact]
    public void Wilson_stays_inside_bounds_at_the_edges()
    {
        var zero = WinRate.Wilson(0, 50);
        var all = WinRate.Wilson(50, 50);
        Assert.True(zero.Low >= 0 && zero.High > 0);
        Assert.True(all.High <= 1 && all.Low < 1);
    }

    [Theory]
    [InlineData(0.6, 0.03, 1025)]
    [InlineData(0.6, 0.02, 2305)]
    public void Sample_size(double p, double margin, int expected) => Assert.Equal(expected, WinRate.SampleSize(p, margin));

    [Fact]
    public void McNemar_counts_only_discordant_pairs()
    {
        Assert.Equal(0, WinRate.McNemar(0, 0));
        Assert.Equal(256.0 / 44.0, WinRate.McNemar(30, 14), 1e-9); // (30 − 14)² ÷ 44 ≈ 5,82 : écart significatif
    }
}
