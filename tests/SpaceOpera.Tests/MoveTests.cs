namespace SpaceOpera.Tests;

using SpaceOpera.Core.Moves;

/// <summary>Jets de personnage : D100 sous le seuil 50 + caractéristique + compétence − difficulté + contexte.</summary>
public class MoveTests
{
    private static MoveCheck Check(int characteristic = 50, int skill = 50, int difficulty = 100, params MoveModifier[] context)
        => new("test", characteristic, skill, difficulty, context);

    [Fact]
    public void Target_follows_the_formula()
    {
        Assert.Equal(50, Check().Target);
        Assert.Equal(65, Check(60, 40, 90, new MoveModifier("Équipement", 10), new MoveModifier("Fatigue", -5)).Target);
    }

    [Fact]
    public void Context_is_clamped_to_plus_or_minus_50()
    {
        Assert.Equal(100, Check(context: [new("A", 40), new("B", 30)]).Target);
        Assert.Equal(0, Check(context: [new("A", -80)]).Target);
    }

    [Theory]
    [InlineData(1, MoveOutcome.Success, true)]
    [InlineData(5, MoveOutcome.Success, true)]
    [InlineData(6, MoveOutcome.Success, false)]
    [InlineData(25, MoveOutcome.Success, false)]
    [InlineData(26, MoveOutcome.Compromise, false)]
    [InlineData(75, MoveOutcome.Compromise, false)]
    [InlineData(76, MoveOutcome.Failure, false)]
    [InlineData(95, MoveOutcome.Failure, false)]
    [InlineData(96, MoveOutcome.Failure, true)]
    [InlineData(100, MoveOutcome.Failure, true)]
    public void Bands_around_a_50_percent_target(int roll, MoveOutcome outcome, bool critical)
        => Assert.Equal((outcome, critical), new MoveBands().Classify(roll, 50));

    [Fact]
    public void Criticals_override_the_target()
    {
        Assert.Equal((MoveOutcome.Success, true), new MoveBands().Classify(3, -100));
        Assert.Equal((MoveOutcome.Failure, true), new MoveBands().Classify(98, 250));
    }

    [Fact]
    public void Roll_is_replayable()
    {
        var a = Moves.Roll(Check(), 77, 2, 4);
        var b = Moves.Roll(Check(), 77, 2, 4);
        Assert.Equal(a.Roll, b.Roll);
        Assert.InRange(a.Roll, 1, 100);
        Assert.Equal(50 - a.Roll, a.Margin);
    }

    [Fact]
    public void Even_check_splits_25_50_25()
    {
        int[] counts = new int[3];
        const int n = 30_000;
        for (int i = 0; i < n; i++) counts[(int)Moves.Roll(Check(), (ulong)i, 0, 0).Outcome]++;
        Assert.Equal(0.25, counts[0] / (double)n, 0.02);
        Assert.Equal(0.50, counts[1] / (double)n, 0.02);
        Assert.Equal(0.25, counts[2] / (double)n, 0.02);
    }
}
