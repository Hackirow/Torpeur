namespace SpaceOpera.Tests;

using SpaceOpera.Core.Moves;

/// <summary>Jets de personnage : moves PbtA sur D100 (échec, compromis, réussite).</summary>
public class MoveTests
{
    [Theory]
    [InlineData(39, MoveOutcome.Failure)]
    [InlineData(40, MoveOutcome.Compromise)]
    [InlineData(69, MoveOutcome.Compromise)]
    [InlineData(70, MoveOutcome.Success)]
    public void Default_bands(int total, MoveOutcome expected) => Assert.Equal(expected, new MoveBands().Classify(total));

    [Fact]
    public void Roll_is_replayable_and_reports_its_modifiers()
    {
        var mods = new[] { new MoveModifier("Navigation", 15), new MoveModifier("Fatigue", -5) };
        var a = Moves.Roll("navigate", 77, 2, 4, mods);
        var b = Moves.Roll("navigate", 77, 2, 4, mods);
        Assert.Equal(a.Roll, b.Roll);
        Assert.InRange(a.Roll, 1, 100);
        Assert.Equal(a.Roll + 10, a.Total);
        Assert.Equal(2, a.Modifiers.Count);
    }

    [Fact]
    public void Unmodified_distribution_matches_bands()
    {
        int[] counts = new int[3];
        const int n = 30_000;
        for (int i = 0; i < n; i++) counts[(int)Moves.Roll("test", (ulong)i, 0, 0, []).Outcome]++;
        Assert.Equal(0.39, counts[0] / (double)n, 0.02);
        Assert.Equal(0.30, counts[1] / (double)n, 0.02);
        Assert.Equal(0.31, counts[2] / (double)n, 0.02);
    }
}
