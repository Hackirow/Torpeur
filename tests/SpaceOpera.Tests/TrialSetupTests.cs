namespace SpaceOpera.Tests;

using SpaceOpera.Bench;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>Situations d'essai du tournoi (n° 2007, 2021, 2049) : ce qu'elles changent, et ce qu'elles laissent en miroir.</summary>
public class TrialSetupTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly TrialSetup Setup = new(File.ReadAllText(Path.Combine(DataDir, "situations", "tranche2-synthetics.json")),
        File.ReadAllText(Path.Combine(DataDir, "trials.json")));

    /// <summary>Le chargeur contrôle chaque situation : un hexagone occupé ou un renvoi inconnu ferait échouer le test.</summary>
    private static World Load(Trial trial, int place = 0, int favoured = 0) => SituationLoader.Parse(Setup.Build(trial, place, favoured, seed: 1));

    private static int Value(World world, string nation) => BattleWatch.ValueOf(TestData.Catalog, world, nation);

    private static int Cycles(World world, string from, string to) => RoutePlanner.Plan(world, from, to, 1).Sum(l => l.Cycles);

    [Fact]
    public void Every_trial_is_a_mirror_in_every_place()
    {
        var distances = new HashSet<int>();
        foreach (var trial in Enum.GetValues<Trial>())
            for (int place = 0; place < Setup.Places; place++)
            {
                var world = Load(trial, place);
                var wild = world.Systems.Where(s => s.IsWild).ToList();
                Assert.Equal(trial == Trial.Nine ? 9 : 5, wild.Count);
                // Vu de A, chaque système sauvage est aussi loin que son double vu de B ; le centre est à égale distance.
                foreach (var system in wild)
                {
                    string twin = system.Id.StartsWith('a') ? "b" + system.Id[1..] : system.Id.StartsWith('b') ? "a" + system.Id[1..] : system.Id;
                    Assert.Equal(Cycles(world, "a1", system.Id), Cycles(world, "b1", twin));
                }
                distances.Add(Cycles(world, "a1", "a7"));
            }
        Assert.True(Setup.Places >= 5);
        Assert.True(distances.Count >= 3, "les places doivent vraiment changer les trajets");
    }

    [Fact]
    public void Half_means_half_the_ships_colonists_and_treasury_for_both()
    {
        World full = Load(Trial.Equal), half = Load(Trial.Half);
        foreach (string nation in new[] { "nation-a", "nation-b" })
        {
            Assert.InRange(100.0 * Value(half, nation) / Value(full, nation), 45, 55);
            Assert.Equal(3, half.Forces.Count(f => f.Nation == nation));
            Assert.Equal(1, half.Forces.Where(f => f.Nation == nation).Sum(f => f.ColonyShips));
            Assert.Equal(full.Nation(nation).Money / 2, half.Nation(nation).Money);
        }
        Assert.Equal(Value(half, "nation-a"), Value(half, "nation-b"));
        // Aucun vaisseau orphelin.
        Assert.Equal(half.Forces.SelectMany(f => f.Ships).Order(), half.Ships.Select(s => s.Id).Order());
    }

    [Theory]
    [InlineData(0, "nation-a", "nation-b")]
    [InlineData(1, "nation-b", "nation-a")]
    public void One_side_gets_one_more_force_at_its_port(int favoured, string stronger, string other)
    {
        World equal = Load(Trial.Equal), extra = Load(Trial.Extra, favoured: favoured);
        Assert.Equal(Value(equal, other), Value(extra, other));
        Assert.Equal(4 * Value(equal, stronger) / 3, Value(extra, stronger));
        var added = Assert.Single(extra.Forces, f => equal.Forces.All(e => e.Id != f.Id));
        Assert.Equal((stronger, extra.Nation(stronger).Capital, 0), (added.Nation, added.Location, added.ColonyShips));
        Assert.All(extra.ShipsOf(added), s => Assert.Equal(added.Id, s.Assignment));
        Assert.Equal(extra.Ships.Count, extra.Ships.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void A_favoured_game_remembers_which_side_was_favoured()
    {
        var tournament = new Tournament(DataDir, "tranche2-synthetics");
        var game = tournament.PlayOne(NationTemper.Balanced, NationTemper.Balanced, seed: 1, shifts: 1, Trial.Extra, place: 2, favoured: 1);
        Assert.Equal((2, 1), (game.Place, game.Favoured));
        Assert.True(game.ValueB > game.ValueA);
        Assert.Null(tournament.PlayOne(NationTemper.Balanced, NationTemper.Balanced, seed: 1, shifts: 1).Favoured);
    }
}
