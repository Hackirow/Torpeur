namespace SpaceOpera.Tests;

using SpaceOpera.Core.Ground;

/// <summary>Indicateurs terrestres (n° 530, 534, 537) et percée (n° 533).</summary>
public class GroundTests
{
    [Fact]
    public void Force_is_the_weaker_of_materiel_and_troop()
    {
        Assert.Equal(40, new GroundUnitState(materiel: 40, troop: 90).Force);
        Assert.Equal(30, new GroundUnitState(materiel: 80, troop: 30).Force);
    }

    [Fact]
    public void Cohesion_never_exceeds_force()
    {
        var unit = new GroundUnitState(materiel: 60, troop: 100, cohesion: 90);
        Assert.Equal(60, unit.Cohesion);
        unit.ChangeCohesion(+50);
        Assert.Equal(60, unit.Cohesion);
    }

    [Fact]
    public void Damage_splits_one_third_force_two_thirds_cohesion()
    {
        var unit = new GroundUnitState();
        unit.TakeDamage(30);
        Assert.Equal(90, unit.Force, 9);
        Assert.Equal(80, unit.Cohesion, 9);
    }

    [Fact]
    public void Heavy_damage_clamps_to_zero()
    {
        var unit = new GroundUnitState();
        unit.TakeDamage(500);
        Assert.Equal(0, unit.Force);
        Assert.Equal(0, unit.Cohesion);
        Assert.Equal(CohesionState.Broken, unit.State());
    }

    [Theory]
    [InlineData(50, CohesionState.Steady)]
    [InlineData(49.9, CohesionState.Shaken)]
    [InlineData(25, CohesionState.Shaken)]
    [InlineData(24.9, CohesionState.Withdrawing)]
    [InlineData(5, CohesionState.Withdrawing)]
    [InlineData(4.9, CohesionState.Broken)]
    public void Cohesion_thresholds(double cohesion, CohesionState expected)
        => Assert.Equal(expected, GroundRules.Default.StateOf(cohesion));

    private static Company[] Companies(int front, int rear) =>
        [.. Enumerable.Repeat(new Company("rifle", CompanyPosition.Front), front),
         .. Enumerable.Repeat(new Company("mortar", CompanyPosition.Rear), rear)];

    [Fact]
    public void Better_maneuver_breaks_through()
    {
        Assert.True(Breakthrough.ReachesRear(60, 50, Companies(4, 2)));
        Assert.False(Breakthrough.ReachesRear(50, 50, Companies(4, 2)));
    }

    [Fact]
    public void Thin_front_is_broken_through()
    {
        Assert.True(Breakthrough.ReachesRear(10, 50, Companies(1, 4)));   // 1 sur 5 < 1/4
        Assert.False(Breakthrough.ReachesRear(10, 50, Companies(1, 3)));  // 1 sur 4 = 1/4
    }

    [Fact]
    public void Shaken_unit_needs_an_order_and_rolls_at_minus_10()
    {
        var rules = GroundRules.Default;
        Assert.True(rules.AttacksOnItsOwn(60));
        Assert.Null(rules.CohesionModifier(60));
        Assert.False(rules.AttacksOnItsOwn(40));
        Assert.Equal(-10, rules.CohesionModifier(40)!.Value);
    }
}
