namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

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


/// <summary>Capacité de commandement (n° 714) et commandants des stations (n° 715).</summary>
public class CommandCapacityTests
{
    [Theory]
    [InlineData(MilitaryRank.Rank2, 1)]
    [InlineData(MilitaryRank.Rank5, 8)]
    [InlineData(MilitaryRank.Rank6, 16)]
    [InlineData(MilitaryRank.Rank7, 32)]
    [InlineData(MilitaryRank.Rank8, 64)]
    [InlineData(MilitaryRank.Rank9, 128)]
    public void Each_rank_doubles_the_one_below(MilitaryRank rank, int expected) =>
        Assert.Equal(expected, Ranks.CommandCapacity(rank));

    [Fact]
    public void Coefficient_is_a_parameter() =>
        Assert.Equal(27, Ranks.CommandCapacity(MilitaryRank.Rank5, factor: 3));

    [Theory]
    [InlineData("bastion.ref1", MilitaryRank.Rank3)]
    [InlineData("fort.ref1", MilitaryRank.Rank4)]
    [InlineData("citadelle.ref1", MilitaryRank.Rank5)]
    [InlineData("cruiser.ref1", MilitaryRank.Rank4)]
    public void Captains_command_ships_and_stations(string design, MilitaryRank expected) =>
        Assert.Equal(expected, Ranks.CaptainOf(TestData.Catalog.Designs[design]));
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
    public void Launched_sortie_keeps_the_rank_of_its_initial_strength()
    {
        var carrier = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "carrier.ref2", Vec2.Zero, 0);
        var state = new BattleState { Seed = 1, Ships = [carrier] };
        // Deux Tours : 4 parasites par impulse au plus (n° 994) ; une aile s'arrête à 2 ici.
        state.Squadrons.Add(new SquadronState { Id = new SquadronId(0), Side = new SideId(0), ParasiteEchelons = new ParasiteEchelons(AileMax: 2) });
        foreach (var m in carrier.Components) m.Powered = true;
        carrier.LaunchOrders.Add(new LaunchParasites(carrier.Id, "fighter.mk1", 4, ParasiteMission.Protect));
        Launch.Apply(state, state.Ships, new BattleJournal());
        var swarm = Assert.Single(state.Swarms);
        Assert.Equal(NavalEchelon.Escadrille, swarm.Echelon);
        swarm.Count = 1;
        Assert.Equal(NavalEchelon.Escadrille, swarm.Echelon);
    }

    [Fact]
    public void Doctrine_sets_the_capacity_of_each_rank()
    {
        var doctrines = CatalogLoader.LoadDoctrines("""
            { "doctrines": [ { "id": "d", "energyPriority": ["Thrust"], "interceptSharePercent": 34, "riskAcceptedPercent": 50,
              "posture": "Balanced", "parasiteEchelons": { "aileMax": 2, "escadrilleMax": 6 } } ] }
            """);
        var sq = new SquadronState { Id = new SquadronId(0), Side = new SideId(0) };
        sq.ApplyDoctrine(doctrines["d"]);
        Assert.Equal(NavalEchelon.Escadrille, sq.ParasiteEchelons.Of(3));
        Assert.Equal(NavalEchelon.Flottille, sq.ParasiteEchelons.Of(7));
        sq.ApplyDoctrine(Doctrine.Standard);
        Assert.Equal(ParasiteEchelons.Default, sq.ParasiteEchelons);
    }

}
