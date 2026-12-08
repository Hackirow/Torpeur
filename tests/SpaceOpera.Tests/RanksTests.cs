namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;

public class RanksTests
{
    [Theory]
    [InlineData(MilitaryRank.Rank1, "enseigne", "cadet")]
    [InlineData(MilitaryRank.Rank5, "capitaine de vaisseau", "colonel")]
    [InlineData(MilitaryRank.Rank9, "amiral", "maréchal")]
    public void Ranks_pair_navy_and_army(MilitaryRank rank, string navy, string army)
    {
        Assert.Equal(navy, Ranks.Name(rank, MilitaryBranch.Navy));
        Assert.Equal(army, Ranks.Name(rank, MilitaryBranch.Army));
    }

    [Fact]
    public void Naval_echelons_rise_with_rank()
    {
        Assert.Null(Ranks.CommandOf(NavalEchelon.Escadrille));
        var ranks = Enum.GetValues<NavalEchelon>().Skip(1).Select(e => (int)Ranks.CommandOf(e)!.Value).ToList();
        Assert.Equal([5, 6, 7, 8, 9], ranks);
        Assert.Equal("contre-amiral", Ranks.NavalName(Ranks.CommandOf(NavalEchelon.Detachement)!.Value));
    }
}
