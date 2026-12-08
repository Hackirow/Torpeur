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


/// <summary>Rangs des sorties de parasites (n° 695, 699, 702).</summary>
public class ParasiteEchelonTests
{
    [Theory]
    [InlineData(1, NavalEchelon.Aile)]
    [InlineData(4, NavalEchelon.Aile)]
    [InlineData(5, NavalEchelon.Escadrille)]
    [InlineData(12, NavalEchelon.Escadrille)]
    [InlineData(13, NavalEchelon.Flottille)]
    public void Sortie_rank_follows_the_number_of_parasites(int count, NavalEchelon expected) =>
        Assert.Equal(expected, ParasiteEchelons.Default.Of(count));

    [Fact]
    public void Sortie_is_commanded_by_a_corvette_frigate_or_ship_captain()
    {
        Assert.Equal(MilitaryRank.Rank3, Ranks.CommandOf(ParasiteEchelons.Default.Of(1)));
        Assert.Equal(MilitaryRank.Rank4, Ranks.CommandOf(ParasiteEchelons.Default.Of(8)));
        Assert.Equal(MilitaryRank.Rank5, Ranks.CommandOf(ParasiteEchelons.Default.Of(20)));
    }

    [Fact]
    public void Swarm_rank_drops_with_losses_and_salvos_have_none()
    {
        var swarm = new SpaceOpera.Core.Battle.SwarmState
        {
            Id = new SpaceOpera.Core.Battle.SwarmId(0), Side = new SpaceOpera.Core.Battle.SideId(0),
            Parasite = TestData.Catalog.Parasite("fighter.mk1"), Count = 10,
        };
        Assert.Equal(NavalEchelon.Escadrille, swarm.Echelon);
        swarm.Count = 3;
        Assert.Equal(NavalEchelon.Aile, swarm.Echelon);
        var salvo = new SpaceOpera.Core.Battle.SwarmState
        {
            Id = new SpaceOpera.Core.Battle.SwarmId(1), Side = new SpaceOpera.Core.Battle.SideId(0),
            Missile = TestData.Catalog.Missiles.Values.First(), Count = 4,
        };
        Assert.Null(salvo.Echelon);
    }
}
