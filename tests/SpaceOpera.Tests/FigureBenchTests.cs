namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

/// <summary>Banc de scénarios tactiques (n° 1654-1656).</summary>
public class FigureBenchTests
{
    [Fact]
    public void Every_figure_and_role_has_its_scenario()
    {
        foreach (var (_, id) in FigureBench.Figures) Assert.NotNull(TestData.Catalog.Scenario(id));
        foreach (var (_, _, id) in FigureBench.Measures) Assert.NotNull(TestData.Catalog.Scenario(id));
        foreach (var id in FigureBench.Roles) Assert.NotNull(TestData.Catalog.Scenario(id));
    }

    [Theory]
    [InlineData(BenchScale.Escadre, 1)]
    [InlineData(BenchScale.Groupe, 3)]
    [InlineData(BenchScale.Force, 6)]
    public void Scale_copies_each_squadron_side_by_side(BenchScale scale, int copies)
    {
        var def = TestData.Catalog.Scenario("pyramide.v");
        var scaled = FigureBench.Scaled(def, scale);
        Assert.Equal(def.Squadrons.Count * copies, scaled.Squadrons.Count);
        Assert.Equal(scaled.Squadrons.Count, scaled.Squadrons.Select(q => q.Id).Distinct().Count());
        // Les copies d'une escadre ne se superposent pas : un pion par hexagone (n° 1362).
        var leads = scaled.Squadrons.Select(q => q.Ships[0].Position).ToList();
        Assert.Equal(leads.Count, leads.Distinct().Count());
        if (copies > 1) Assert.NotNull(ScenarioBuilder.Build(TestData.Catalog, scaled, 1));
    }

    [Fact]
    public void Temperaments_are_set_per_side()
    {
        var def = FigureBench.WithTemperaments(TestData.Catalog.Scenario("pyramide.x"), Temperament.Bold, Temperament.Prudent);
        Assert.All(def.Squadrons, q => Assert.Equal(q.Side == 0 ? Temperament.Bold : Temperament.Prudent, q.Commander!.Temperament));
    }

    [Fact]
    public void Convoy_holds_its_course_to_the_exit()
    {
        var replay = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario("role.escorte"), 1);
        Assert.All(replay.Snapshots.TakeWhile(s => !s.Squadrons[0].Broken), s => Assert.Equal(Maneuver.Disengage, s.Squadrons[0].Maneuver));
        var convoy = replay.Snapshots[^1].Ships.Where(sh => sh.Squadron.Value == 0).ToList();
        var start = replay.Snapshots[0].Ships.Where(sh => sh.Squadron.Value == 0).ToList();
        Assert.True(convoy[0].Position.X > start[0].Position.X); // il avance vers la sortie est
    }
}
