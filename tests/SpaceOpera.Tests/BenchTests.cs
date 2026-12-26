namespace SpaceOpera.Tests;

using SpaceOpera.Bench;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>Bancs d'essai (n° 1792) : chaque scène s'ouvre seule sur une situation.</summary>
public class BenchTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");

    private static (int Code, string Output, string Errors) Run(params string[] args)
    {
        var output = new StringWriter();
        var errors = new StringWriter();
        int code = Bench.Run([.. args, "--data", DataDir], output, errors);
        return (code, output.ToString(), errors.ToString());
    }

    [Fact]
    public void The_bench_lists_its_scenes()
    {
        var (code, output, _) = Run("list");
        Assert.Equal(0, code);
        Assert.All(Bench.Scenes, scene => Assert.Contains(scene.Name, output));
    }

    [Fact]
    public void An_unknown_scene_is_refused()
    {
        var (code, _, errors) = Run("tempest");
        Assert.Equal(1, code);
        Assert.Contains("tempest", errors);
    }

    [Fact]
    public void The_naval_scene_opens_alone_and_shows_its_input_and_output()
    {
        var (code, output, _) = Run("naval", "--place", "b1", "--move", "force-a:b1", "--war", "nation-a:nation-b");
        Assert.Equal(0, code);
        Assert.Contains("demande : b1", output);
        Assert.Contains("défenseur Nation B", output);
        Assert.Contains("posture Nation A / Nation B : Enemy", output);
        Assert.Contains("issue : ", output);
        Assert.Equal(6, output.Split('\n').Count(line => line.TrimStart().StartsWith("vaisseau", StringComparison.Ordinal)));

        // Même contexte, même sortie.
        Assert.Equal(output, Run("naval", "--place", "b1", "--move", "force-a:b1", "--war", "nation-a:nation-b").Output);
    }

    [Fact]
    public void Without_a_war_the_naval_scene_says_there_is_no_battle()
    {
        var (code, output, _) = Run("naval", "--place", "b1", "--move", "force-a:b1");
        Assert.Equal(0, code);
        Assert.Contains("pas de bataille", output);
    }

    [Fact]
    public void The_naval_bench_can_save_the_state_after_the_battle()
    {
        string path = Path.Combine(Path.GetTempPath(), "bench-naval-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.Equal(0, Run("naval", "--place", "b1", "--move", "force-a:b1", "--war", "nation-a:nation-b", "--save", path).Code);
            var world = SituationLoader.Load(path);
            Assert.Contains(world.Ships, s => s.Fate != ShipFate.InService);
            Assert.All(world.Ships, s => Assert.Single(s.Career, c => c.Event == "battle"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_cycle_system_plays_alone()
    {
        var (code, output, _) = Run("strategy", "--system", "production", "--cycles", "10");
        Assert.Equal(0, code);
        Assert.Contains("Production / Produced", output);
        Assert.DoesNotContain("Market /", output);
        Assert.DoesNotContain("Movement /", output);
    }

    [Theory]
    [InlineData("strategy")]
    [InlineData("strategy", "--system", "weather")]
    [InlineData("naval")]
    [InlineData("naval", "--place", "nowhere")]
    [InlineData("tournament", "--seeds", "0")]
    [InlineData("tournament", "--trial", "rainy")]
    [InlineData("tournament", "--trial", "2")] // un numéro n'est pas un nom
    [InlineData("naval", "--place", "b1", "--move", "force-z:b1")]
    [InlineData("naval", "--place", "c6", "--engage", "force-a:maybe")]
    public void A_wrong_context_is_refused(params string[] args)
    {
        var (code, _, errors) = Run(args);
        Assert.Equal(1, code);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void A_tournament_judges_its_games_on_the_criteria()
    {
        static GameResult Game(NationTemper a, NationTemper b, int? winner, params string[] levers) =>
            new(a, b, 1, winner, 6, 6, 100, 100, new HashSet<string>(levers), "x");
        var output = new StringWriter();
        Tournament.Print(
        [
            // Couples différents : la prudente gagne ses deux parties, l'une chez A, l'autre chez B.
            Game(NationTemper.Prudent, NationTemper.Balanced, 0, "déplacer"),
            Game(NationTemper.Balanced, NationTemper.Prudent, 1, "déplacer"),
            // Tempéraments égaux : elles ne comptent que pour l'avantage de la place.
            Game(NationTemper.Balanced, NationTemper.Balanced, 0, "coloniser"),
            Game(NationTemper.Balanced, NationTemper.Balanced, 1, "coloniser"),
        ], output);

        string text = output.ToString();
        Assert.Matches("contrôle.* A gagne 50 % .*tenu", text);
        Assert.Matches("Prudent contre toutes : gagne 100 % .*RATÉ", text);
        Assert.Matches("Balanced contre toutes : gagne 0 % .*tenu", text);
        Assert.Matches("levier déplacer +dans 100 % .*tenu", text);
        Assert.Matches("levier coloniser +dans +0 % .*RATÉ", text);
    }

    [Fact]
    public void A_tournament_counts_the_games_that_really_differ_and_the_wins_of_each_place()
    {
        static GameResult Game(int seed, int? winner, string choices) =>
            new(NationTemper.Prudent, NationTemper.Balanced, seed, winner, 6, 6, 100, 100, new HashSet<string>(), choices);
        var output = new StringWriter();
        // Quatre graines, mais deux parties seulement : la même suite de choix revient trois fois.
        Tournament.Print([Game(1, 0, "x"), Game(2, 0, "x"), Game(3, 1, "y"), Game(4, null, "x")], output);

        Assert.Contains("4 parties, A gagne 2, B gagne 1, égalités 1", output.ToString());
        Assert.Contains("parties différentes 2 sur 4", output.ToString());
    }
}
