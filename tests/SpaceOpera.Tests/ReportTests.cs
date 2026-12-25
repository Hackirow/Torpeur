namespace SpaceOpera.Tests;

using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Reports;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Rapports des ministres de la tranche 2 (n° 382, 1869).</summary>
public class ReportTests
{
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs =
        BuildingLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "buildings.json"));

    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    /// <summary>Joue des shifts entiers, cycle par cycle : une interruption n'arrête pas le test.</summary>
    private static void PlayShifts(Orchestrator loop, int shifts)
    {
        for (int cycle = 0; cycle < shifts * 10; cycle++) loop.Advance(TurnStep.Cycle);
    }

    private static Report Of(World world, string nation, ReportDomain domain) =>
        world.Reports.Single(r => r.Nation == nation && r.Domain == domain);

    [Fact]
    public void Each_nation_receives_one_report_per_domain_at_the_end_of_the_shift()
    {
        var world = Tranche2();
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);

        for (int cycle = 0; cycle < 9; cycle++) loop.Advance(TurnStep.Cycle);
        Assert.Empty(world.Reports);
        Assert.Equal(world.Nations.Count * 4, world.ReportDrafts.Count);

        loop.Advance(TurnStep.Cycle);

        Assert.Empty(world.ReportDrafts);
        Assert.Equal(world.Nations.Count * 4, world.Reports.Count);
        foreach (var nation in world.Nations)
            foreach (var domain in Enum.GetValues<ReportDomain>())
            {
                var report = Of(world, nation.Id, domain);
                // Source et trois dates (n° 382) : faits depuis le cycle 0, rédigé et reçu au cycle 9.
                Assert.Equal(ReportSystem.SourceOf(domain), report.Source);
                Assert.Equal(0, report.Facts);
                Assert.Equal(9, report.Written);
                Assert.Equal(9, report.Received);
            }
        Assert.Equal(world.Nations.Count * 4, loop.Journal.Events.Count(e => e.Type.StartsWith("ReportDelivered:", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_report_says_what_the_journal_says_without_bias()
    {
        var world = Tranche2();
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);
        Assert.True(StrategicLoop.OrderMove(loop, "force-a", "a2"));

        PlayShifts(loop, 1);
        var events = loop.Journal.Events;

        // Économie : la Mineure 1 a vendu ses repas à B seule ; son rapport dit la quantité et le prix du journal.
        var shipped = events.Single(e => e.Type == "TradeShipped:meal" && e.Source == 2);
        var seller = Of(world, "mineure-1", ReportDomain.Economy);
        var buyer = Of(world, "nation-b", ReportDomain.Economy);
        Assert.Equal((long)shipped.Values[0], seller.Line("sold:meal"));
        Assert.Equal((long)events.Where(e => e.Type == "TradeShipped:meal" && e.Target == 1).Sum(e => e.Values[0]), buyer.Line("bought:meal"));
        Assert.Equal((long)shipped.Values[3], seller.Line("income"));
        Assert.True(buyer.Line("spent") >= seller.Line("income"));
        // La production rapportée est la somme des événements de production de la planète.
        long meals = (long)events.Where(e => e.Type == "Produced:meal" && e.Source == 0).Sum(e => e.Values[3]);
        Assert.Equal(meals, Of(world, "nation-a", ReportDomain.Economy).Line("produced:meal"));

        // Diplomatie : les versements des trois mineures font la caisse de la ligue.
        Assert.True(Of(world, "mineure-1", ReportDomain.Diplomacy).Line("league-paid") > 0);
        Assert.Equal(world.Leagues[0].Treasury, world.Nations.Sum(x => Of(world, x.Id, ReportDomain.Diplomacy).Line("league-paid")));
        // Flotte : le départ de la force de A ; celle de B s'entraîne à quai.
        Assert.Equal(1, Of(world, "nation-a", ReportDomain.Fleet).Line("force-departed"));
        Assert.True(Of(world, "nation-b", ReportDomain.Fleet).Line("training-points") > 0);
        // Rien à signaler : le rapport existe, vide.
        Assert.Empty(Of(world, "mineure-2", ReportDomain.Colonies).Lines);
    }

    [Fact]
    public void A_colony_and_its_province_reach_the_colonies_report()
    {
        var world = Tranche2();
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);
        Assert.True(StrategicLoop.OrderMove(loop, "force-b", "b6"));
        long founded = 0, provinces = 0;

        for (int shift = 0; shift < 6; shift++)
        {
            PlayShifts(loop, 1);
            var report = Of(world, "nation-b", ReportDomain.Colonies);
            founded += report.Line("colony-founded");
            provinces += report.Line("province-founded");
        }

        Assert.Equal(1, founded);
        Assert.Equal(1, provinces);
    }

    [Fact]
    public void Only_the_reports_of_the_last_shift_are_kept()
    {
        var world = Tranche2();
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);

        PlayShifts(loop, 2);

        Assert.Equal(world.Nations.Count * 4, world.Reports.Count);
        Assert.All(world.Reports, r => Assert.Equal(10, r.Facts));
    }

    [Fact]
    public void A_game_saved_in_the_middle_of_a_shift_loses_no_fact()
    {
        var straight = Tranche2();
        var loop = StrategicLoop.Create(straight, Defs, TestData.Market);
        for (int cycle = 0; cycle < 10; cycle++) loop.Advance(TurnStep.Cycle);

        var world = Tranche2();
        var first = StrategicLoop.Create(world, Defs, TestData.Market);
        for (int cycle = 0; cycle < 4; cycle++) first.Advance(TurnStep.Cycle);
        var resumed = SituationLoader.Parse(SituationLoader.Save(world));
        var second = StrategicLoop.Create(resumed, Defs, TestData.Market);
        for (int cycle = 4; cycle < 10; cycle++) second.Advance(TurnStep.Cycle);

        var expected = Of(straight, "nation-a", ReportDomain.Economy);
        var actual = Of(resumed, "nation-a", ReportDomain.Economy);
        Assert.Equal(expected.Lines, actual.Lines);
        Assert.Equal(0, actual.Facts);
    }
}
