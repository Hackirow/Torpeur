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
        Assert.Equal("contre-amiral", Ranks.Name(Ranks.CommandOf(NavalEchelon.Division)!.Value, MilitaryBranch.Navy));
    }

    [Fact]
    public void Empire_can_rename_common_terms()
    {
        Assert.Empty(MilitaryTerms.Common.Validate());
        var custom = MilitaryTerms.Common with { NavalEchelons = ["essaim", "flottille", "escadre", "division", "flotte", "grande flotte"] };
        Assert.Equal("grande flotte", custom.Echelon(NavalEchelon.Armada));
        Assert.Equal("division", MilitaryTerms.Common.Echelon(NavalEchelon.Division));
        Assert.NotEmpty((custom with { ArmyRanks = ["soldat"] }).Validate());
    }

    [Fact]
    public void Scenario_echelon_sets_commander_rank()
    {
        var state = SpaceOpera.Data.ScenarioBuilder.Build(TestData.Catalog, TestData.Catalog.Scenario("duel.patrouille-escorte"), 1);
        Assert.All(state.Squadrons, sq => Assert.Equal(NavalEchelon.Flottille, sq.Echelon));
        Assert.All(state.Squadrons, sq => Assert.Equal(MilitaryRank.Rank5, sq.CommanderRank)); // capitaine de vaisseau
        var carrier = SpaceOpera.Data.ScenarioBuilder.Build(TestData.Catalog, TestData.Catalog.Scenario("duel.porteur-croiseur"), 1);
        Assert.All(carrier.Squadrons, sq => Assert.Equal(MilitaryRank.Rank6, sq.CommanderRank)); // escadre : commodore
        var promoted = new SpaceOpera.Core.Battle.SquadronState { Id = new(0), Side = new(0), Commander = new() { Rank = MilitaryRank.Rank7 } };
        Assert.Equal(MilitaryRank.Rank7, promoted.CommanderRank);
    }
}

