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

    [Theory]
    [InlineData(NavalEchelon.Aile, "capitaine de corvette")]
    [InlineData(NavalEchelon.Escadrille, "capitaine de frégate")]
    [InlineData(NavalEchelon.Flottille, "capitaine de vaisseau")]
    [InlineData(NavalEchelon.Escadre, "commodore")]
    [InlineData(NavalEchelon.Division, "contre-amiral")]
    [InlineData(NavalEchelon.Flotte, "vice-amiral")]
    [InlineData(NavalEchelon.Armada, "amiral")]
    public void Naval_echelons_follow_n699(NavalEchelon echelon, string rank) =>
        Assert.Equal(rank, Ranks.Name(Ranks.CommandOf(echelon), MilitaryBranch.Navy));

    [Theory]
    [InlineData(ArmyEchelon.Compagnie, "capitaine")]
    [InlineData(ArmyEchelon.Bataillon, "major")]
    [InlineData(ArmyEchelon.Regiment, "colonel")]
    [InlineData(ArmyEchelon.Brigade, "brigadier")]
    [InlineData(ArmyEchelon.Division, "divisionnaire")]
    [InlineData(ArmyEchelon.Corps, "général")]
    [InlineData(ArmyEchelon.Armee, "maréchal")]
    public void Army_echelons_follow_n700(ArmyEchelon echelon, string rank) =>
        Assert.Equal(rank, Ranks.Name(Ranks.CommandOf(echelon), MilitaryBranch.Army));

    [Fact]
    public void Ship_captains_follow_hull()
    {
        Assert.Equal(MilitaryRank.Rank3, Ranks.CaptainOf(HullCategory.Escort));
        Assert.Equal(MilitaryRank.Rank4, Ranks.CaptainOf(HullCategory.Cruiser));
        Assert.Equal(MilitaryRank.Rank5, Ranks.CaptainOf(HullCategory.Carrier));
        Assert.Equal(MilitaryRank.Rank2, Ranks.CaptainOf(HullCategory.Fighter));
        Assert.Null(Ranks.CaptainOf(HullCategory.Liner));
    }

    [Fact]
    public void Empire_can_rename_common_terms()
    {
        Assert.Empty(MilitaryTerms.Common.Validate());
        var custom = MilitaryTerms.Common with { NavalEchelons = ["aile", "essaim", "flottille", "escadre", "division", "flotte", "grande flotte"] };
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

