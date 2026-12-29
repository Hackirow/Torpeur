namespace SpaceOpera.Tests;

using SpaceOpera.Bench;
using SpaceOpera.Core.State;

/// <summary>Verdict du tournoi dans chaque situation d'essai (n° 2007, 2021, 2048, 2049), sur des parties écrites à la main.</summary>
public class TrialVerdictTests
{
    private const NationTemper Prudent = NationTemper.Prudent, Balanced = NationTemper.Balanced,
        Aggressive = NationTemper.Aggressive, Chaotic = NationTemper.Chaotic;

    private static GameResult Game(NationTemper a, NationTemper b, int? winner, int? favoured = null) =>
        new(a, b, 1, winner, 6, 6, 100, 100, new HashSet<string>(), "x") { Favoured = favoured };

    /// <summary>Dix parties d'un couple, camps échangés : la première en gagne <paramref name="won"/>, les autres sont perdues.</summary>
    private static IEnumerable<GameResult> Ten(NationTemper first, NationTemper second, int won, bool favoured = false) =>
        Enumerable.Range(0, 10).Select(i => i % 2 == 0
            ? Game(first, second, i < won ? 0 : 1, favoured ? 0 : null)
            : Game(second, first, i < won ? 1 : 0, favoured ? 1 : null));

    private static string Print(Trial trial, params IEnumerable<GameResult>[] series)
    {
        var output = new StringWriter();
        TrialVerdict.Print(trial, [.. series.SelectMany(s => s)], output);
        return output.ToString();
    }

    [Fact]
    public void A_tally_counts_both_sides_and_keeps_draws_apart()
    {
        GameResult[] games =
        [
            Game(Prudent, Aggressive, 0), Game(Aggressive, Prudent, 1), Game(Prudent, Aggressive, 1), Game(Aggressive, Prudent, null),
            Game(Prudent, Prudent, 0),  // contre elle-même : ne compte pas
            Game(Prudent, Chaotic, 0),  // autre adversaire
        ];
        var tally = TrialVerdict.Of(games, Prudent, [Aggressive]);
        Assert.Equal(new Tally(2, 1, 1), tally);
        Assert.Equal((50, 67), ((int)Math.Round(tally.Share), (int)Math.Round(tally.DecidedShare)));
        Assert.Equal(new Tally(3, 1, 1), TrialVerdict.Of(games, Prudent, [Aggressive, Chaotic]));
    }

    [Fact]
    public void Only_the_games_with_the_extra_force_count_for_the_favoured_side()
    {
        GameResult[] games = [Game(Aggressive, Prudent, 0, favoured: 0), Game(Aggressive, Prudent, 1, favoured: 1), Game(Prudent, Aggressive, 1, favoured: 1)];
        Assert.Equal(new Tally(2, 0, 0), TrialVerdict.Of(games, Aggressive, [Prudent], favoured: true));
        Assert.Equal(new Tally(1, 0, 0), TrialVerdict.Of(games, Prudent, [Aggressive], favoured: true));
    }

    [Fact]
    public void Equal_means_look_for_the_triangle_and_its_witness()
    {
        string text = Print(Trial.Equal, Ten(Prudent, Aggressive, 6), Ten(Aggressive, Chaotic, 6), Ten(Chaotic, Prudent, 5),
            Ten(Balanced, Prudent, 5), Ten(Balanced, Aggressive, 5), Ten(Balanced, Chaotic, 8));
        Assert.Matches("triangle, Prudent contre Aggressive : gagne 60 % .*: tenu", text);
        Assert.Matches("triangle, Aggressive contre Chaotic : gagne 60 % .*: tenu", text);
        Assert.Matches("triangle, Chaotic contre Prudent : gagne 50 % .*: RATÉ, de 55 à 65 %", text);
        Assert.Matches("témoin, Balanced contre Prudent : gagne 50 % .*: tenu", text);
        Assert.Matches("témoin, Balanced contre Chaotic : gagne 80 % .*: RATÉ, de 45 à 55 %", text);
        Assert.Matches("Balanced contre toutes : gagne 60 % .*: tenu", text);
    }

    [Theory]
    [InlineData(Trial.Half, NationTemper.Prudent, NationTemper.Aggressive, NationTemper.Chaotic)]
    [InlineData(Trial.Nine, NationTemper.Chaotic, NationTemper.Prudent, NationTemper.Aggressive)]
    public void A_temper_must_win_its_own_situation_and_beat_its_witness(Trial trial, NationTemper home, NationTemper first, NationTemper second)
    {
        // 14 victoires sur 20 pour elle, 10 sur 20 pour l'équilibrée à sa place.
        string held = Print(trial, Ten(home, first, 8), Ten(home, second, 6), Ten(Balanced, first, 5), Ten(Balanced, second, 5), Ten(Balanced, home, 10));
        Assert.Matches($"{home} dans sa situation : gagne 70 % .*: tenu", held);
        Assert.Matches($"{home} et l'équilibrée à sa place : 70 % contre 50 % : tenu", held);

        // Gagner toujours est aussi un échec, et l'égalité avec le témoin ne suffit pas.
        string failed = Print(trial, Ten(home, first, 10), Ten(home, second, 10), Ten(Balanced, first, 10), Ten(Balanced, second, 10));
        Assert.Matches($"{home} dans sa situation : gagne 100 % .*: RATÉ, de 55 à 75 %", failed);
        Assert.Matches($"{home} et l'équilibrée à sa place : 100 % contre 100 % : RATÉ", failed);
    }

    [Fact]
    public void The_aggressive_makes_more_of_an_extra_force_than_the_prudent()
    {
        string text = Print(Trial.Extra, Ten(Aggressive, Prudent, 6, favoured: true), Ten(Aggressive, Chaotic, 7, favoured: true),
            Ten(Balanced, Prudent, 6, favoured: true), Ten(Balanced, Chaotic, 6, favoured: true),
            Ten(Prudent, Aggressive, 7, favoured: true), Ten(Prudent, Chaotic, 8, favoured: true));
        Assert.Matches("Aggressive dans sa situation : gagne 65 % de 20 parties .*: tenu", text);
        Assert.Matches("Aggressive et l'équilibrée à sa place : 65 % contre 60 % : tenu", text);
        Assert.Matches("force de plus, téméraire et prudente : 65 % contre 75 % : RATÉ", text);
    }
}
