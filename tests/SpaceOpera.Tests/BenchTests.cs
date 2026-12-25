namespace SpaceOpera.Tests;

using SpaceOpera.Bench;
using SpaceOpera.Core.Fleet;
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
    [InlineData("naval", "--place", "b1", "--move", "force-z:b1")]
    [InlineData("naval", "--place", "c6", "--engage", "force-a:maybe")]
    public void A_wrong_context_is_refused(params string[] args)
    {
        var (code, _, errors) = Run(args);
        Assert.Equal(1, code);
        Assert.NotEmpty(errors);
    }
}
