namespace SpaceOpera.Tests;

using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>État de partie et situation de la tranche 2 (n° 1789, 1790, 1796, 1797, 1799, 1808, 1809).</summary>
public class SituationTests
{
    private static string PathOf(string id) => Path.Combine(AppContext.BaseDirectory, "data", "situations", id + ".json");

    private static World Tranche2() => SituationLoader.Load(PathOf("tranche2"));

    [Fact]
    public void Tranche2_has_three_constellations_of_six_systems_linked_by_tunnels()
    {
        var world = Tranche2();
        Assert.Equal(3, world.Constellations.Count);
        Assert.All(world.Constellations, c => Assert.Equal(6, world.SystemsIn(c.Id).Count()));
        Assert.Single(world.TunnelsFrom("alpha"));
        Assert.Equal(2, world.TunnelsFrom("centre").Count());
        Assert.Single(world.TunnelsFrom("beta"));
    }

    [Fact]
    public void Each_nation_holds_five_provinces_at_home_one_colony_in_the_centre_and_leaves_one_system_to_colonise()
    {
        var world = Tranche2();
        foreach (var (nation, home) in new[] { ("nation-a", "alpha"), ("nation-b", "beta") })
        {
            Assert.Equal(5, world.ProvincesOf(nation).Count(s => s.Constellation == home));
            Assert.Single(world.ProvincesOf(nation), s => s.Constellation == "centre");
            Assert.Single(world.SystemsIn(home), s => s.IsWild);
        }
    }

    [Fact]
    public void The_centre_holds_a_league_of_three_minors_one_system_each_and_one_wild_system()
    {
        var world = Tranche2();
        var league = Assert.Single(world.Leagues);
        Assert.Equal(3, league.Members.Count);
        Assert.All(league.Members, m =>
        {
            Assert.Equal(NationKind.Minor, world.Nation(m).Kind);
            Assert.Single(world.ProvincesOf(m));
        });
        Assert.Single(world.SystemsIn("centre"), s => s.IsWild);
    }

    [Fact]
    public void A_lone_province_in_a_constellation_is_the_capital_of_its_own_region()
    {
        var world = Tranche2();
        var colony = world.ProvincesOf("nation-a").Single(s => s.Constellation == "centre");
        Assert.Contains(world.Regions, r => r.Nation == "nation-a" && r.Constellation == "centre" && r.Capital == colony.Id);
    }

    [Fact]
    public void Saving_then_loading_gives_back_the_same_situation()
    {
        var world = Tranche2();
        world.System("a6").Owner = "nation-a";
        world.Cycle = 42;
        string saved = SituationLoader.Save(world);
        var again = SituationLoader.Parse(saved);
        Assert.Equal(42, again.Cycle);
        Assert.Equal("nation-a", again.System("a6").Owner);
        Assert.Equal(saved, SituationLoader.Save(again));
    }

    [Theory]
    [InlineData("\"capital\": \"a1\"", "\"capital\": \"b2\"", "ne lui appartient pas")]
    [InlineData("\"hex\": [2, 0]", "\"hex\": [0, 0]", "plusieurs objets sur le même hexagone")]
    [InlineData("\"constellation\": \"beta\",\n        \"hex\": [-2, 1]", "\"constellation\": \"centre\",\n        \"hex\": [-3, 1]", "deux constellations différentes")]
    [InlineData("\"members\": [\n        \"mineure-1\"", "\"members\": [\n        \"nation-a\"", "n'est pas une nation mineure")]
    public void A_faulty_situation_is_refused_with_its_fault(string from, string to, string fault)
    {
        string json = File.ReadAllText(PathOf("tranche2"));
        Assert.Contains(from, json);
        var error = Assert.Throws<CatalogException>(() => SituationLoader.Parse(ReplaceFirst(json, from, to)));
        Assert.Contains(error.Errors, e => e.Contains(fault, StringComparison.Ordinal));
    }

    private static string ReplaceFirst(string text, string from, string to)
    {
        int at = text.IndexOf(from, StringComparison.Ordinal);
        return text[..at] + to + text[(at + from.Length)..];
    }
}
