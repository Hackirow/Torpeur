namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;

/// <summary>État d'un secteur lu sur ses cases (n° 551).</summary>
public class SectorConditionTests
{
    [Theory]
    [InlineData(0, 8, SectorCondition.Intact)]
    [InlineData(1, 8, SectorCondition.Damaged)]
    [InlineData(3, 8, SectorCondition.Damaged)]
    [InlineData(4, 8, SectorCondition.Critical)]
    [InlineData(7, 8, SectorCondition.Critical)]
    [InlineData(8, 8, SectorCondition.Destroyed)]
    [InlineData(2, 5, SectorCondition.Damaged)]
    [InlineData(3, 5, SectorCondition.Critical)]
    [InlineData(0, 0, SectorCondition.Intact)]
    public void Condition_follows_destroyed_cells(int destroyed, int total, SectorCondition expected)
        => Assert.Equal(expected, new SectorConditionRule().Of(destroyed, total));

    [Fact]
    public void Rejects_impossible_counts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SectorConditionRule().Of(-1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SectorConditionRule().Of(5, 4));
    }
}
