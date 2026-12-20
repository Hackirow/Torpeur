namespace SpaceOpera.Tests;

using SpaceOpera.Core.Geometry;
using SpaceOpera.Data;

/// <summary>Mises en place d'un scénario de référence (fil TEST, P1 validée par JB le 21/12).</summary>
public class ScenarioLayoutsTests
{
    [Fact]
    public void Offsets_are_centred_on_the_file_layout()
    {
        Assert.Equal([-10.0, 0.0, 10.0], ScenarioLayouts.Offsets(3));
        Assert.Equal([-5.0, 5.0], ScenarioLayouts.Offsets(2));
        Assert.Equal([0.0], ScenarioLayouts.Offsets(1));
    }

    [Fact]
    public void The_arriving_side_moves_sideways_with_its_emergence_and_waypoints()
    {
        var sc = TestData.Catalog.Scenario("siege.bastion");
        var moved = ScenarioLayouts.Shifted(TestData.Catalog, sc, 10);
        Assert.Equal("siege.bastion.L+10", moved.Id);
        // Le pion des croiseurs glisse de 10 cases perpendiculairement à l'axe qui le joint au Bastion.
        var lead = sc.Squadrons[0].Ships[0].Position;
        var shift = moved.Squadrons[0].Ships[0].Position - lead;
        var axis = sc.Squadrons[1].Ships[0].Position - lead;
        Assert.Equal(10, shift.Length, 9);
        Assert.Equal(0, shift.X * axis.X + shift.Y * axis.Y, 9);
        Assert.True(shift.Y > 0);
        Assert.Equal(sc.Emergence!.Center + shift, moved.Emergence!.Center);
        // Le défenseur, une station, ne bouge pas.
        Assert.Equal(sc.Squadrons[1], moved.Squadrons[1]);
    }

    [Fact]
    public void The_shifted_scenario_still_builds_and_keeps_its_seed_draws()
    {
        var sc = TestData.Catalog.Scenario("siege.bastion");
        var moved = ScenarioLayouts.Shifted(TestData.Catalog, sc, -10);
        Assert.Empty(ScenarioBuilder.Validate(moved, TestData.Catalog));
        Assert.Equal(ScenarioBuilder.Build(TestData.Catalog, sc, 1).Ships.Count, ScenarioBuilder.Build(TestData.Catalog, moved, 1).Ships.Count);
    }
}
