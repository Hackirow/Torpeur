namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Revenu d'une nation et caisse commune d'une ligue (n° 1801, 1868).</summary>
public class LeagueTreasuryTests
{
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs =
        BuildingLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "buildings.json"));

    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    private static BattleJournal EndShift(World world)
    {
        var journal = new BattleJournal();
        new DiplomacySystem(world).RunCycle(UniversalClock.CyclesPerShift - 1, journal, _ => { });
        return journal;
    }

    [Fact]
    public void A_member_pays_a_tenth_of_its_revenue_at_the_end_of_the_shift()
    {
        var world = Tranche2();
        var member = world.Nation("mineure-1");
        member.Money = 2000;
        member.Revenue = 135;

        var journal = EndShift(world);

        // 10 % de 135, en entiers : 13.
        Assert.Equal(13, world.Leagues[0].Treasury);
        Assert.Equal(1987, member.Money);
        var paid = journal.Events.Single(e => e.Type == "LeaguePaid:ligue");
        Assert.Equal([135, 13, 13], paid.Values);
    }

    [Fact]
    public void Nothing_is_paid_before_the_end_of_the_shift_or_without_revenue()
    {
        var world = Tranche2();
        world.Nation("mineure-1").Revenue = 500;
        var journal = new BattleJournal();
        new DiplomacySystem(world).RunCycle(3, journal, _ => { });
        Assert.Equal(0, world.Leagues[0].Treasury);

        world.Nation("mineure-1").Revenue = 0;
        Assert.Empty(EndShift(world).Events);
    }

    [Fact]
    public void A_nation_outside_a_league_keeps_its_whole_revenue()
    {
        var world = Tranche2();
        var major = world.Nation("nation-a");
        major.Revenue = 1000;
        long before = major.Money;

        EndShift(world);

        Assert.Equal(before, major.Money);
        Assert.Equal(0, world.Leagues[0].Treasury);
    }

    [Fact]
    public void Revenue_is_what_the_sales_of_the_shift_bring_in()
    {
        var world = Tranche2();
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);

        loop.Advance(TurnStep.Shift);

        // Au premier shift, les trois mineures (rangs 2 à 4) vendent leurs repas à A et à B, et A son organique à B.
        long Sales(int planet) => (long)loop.Journal.Events.Where(e => e.Type == "TradeShipped:meal" && e.Source == planet).Sum(e => e.Values[3]);
        var seller = world.Nation("mineure-1");
        long sold = Sales(2);
        Assert.True(sold > 0);
        Assert.Equal(sold, seller.Revenue);
        Assert.Equal(0, world.Nation("nation-b").Revenue);
        long Share(long revenue) => revenue * DiplomacySystem.LeagueShare / 100;
        Assert.Equal(Share(sold) + Share(Sales(3)) + Share(Sales(4)), world.Leagues[0].Treasury);
        Assert.Equal(2000 + sold - Share(sold), seller.Money);
    }

    [Fact]
    public void The_treasury_and_the_revenue_are_saved_with_the_game()
    {
        var world = Tranche2();
        world.Leagues[0].Treasury = 42;
        world.Nation("mineure-2").Revenue = 7;

        var again = SituationLoader.Parse(SituationLoader.Save(world));

        Assert.Equal(42, again.Leagues[0].Treasury);
        Assert.Equal(7, again.Nation("mineure-2").Revenue);
    }
}
