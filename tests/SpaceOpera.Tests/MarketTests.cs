namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>Marché et commerce de la tranche 2 (n° 1837 à 1840).</summary>
public class MarketTests
{
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs =
        BuildingLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "buildings.json"));

    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    private static BattleJournal Run(World world, int shifts, long first = 0)
    {
        var production = new ProductionSystem(world, Defs);
        var market = new MarketSystem(world, Defs);
        var journal = new BattleJournal();
        for (long cycle = first; cycle < first + shifts * UniversalClock.CyclesPerShift; cycle++)
        {
            production.RunCycle(cycle, journal, _ => { });
            market.RunCycle(cycle, journal, _ => { });
            world.Cycle = cycle + 1;
        }
        return journal;
    }

    [Theory]
    [InlineData(0, 0, 100)]
    [InlineData(1000, 1000, 100)]
    [InlineData(12000, 8000, 75)]   // 100 + 75 × (8 000 − 12 000) ÷ 12 000
    [InlineData(8000, 12000, 125)]
    [InlineData(1000, 0, 25)]
    [InlineData(0, 1000, 175)]
    public void The_price_follows_the_flows_of_the_shift(long offer, long demand, int price) =>
        Assert.Equal(price, MarketSystem.Price(offer, demand));

    [Fact]
    public void The_value_of_a_resource_is_the_work_its_recipe_holds()
    {
        var values = ResourceValue.Of(Defs);
        // Ferme : 100 personnes pour 2 000 unités d'organique.
        Assert.Equal(50_000, values["organic"]);
        // Cantina : 100 personnes et 5 000 d'organique (250 shifts de travail) pour 4 000 repas.
        Assert.Equal(87_500, values["meal"]);
        Assert.False(values.ContainsKey("energy"));
        Assert.All(values, v => Assert.True(v.Value > 0, v.Key));
    }

    [Fact]
    public void Inhabitants_eat_one_meal_and_use_one_good_per_shift()
    {
        var world = Tranche2();
        var planet = world.Planet("a1-prime");
        planet.Buildings.Clear();
        planet.Stocks["meal"] = 10_000;
        planet.Stocks["goods"] = 3_000;

        var journal = Run(world, 1);

        Assert.Equal(2_000, planet.Stock("meal"));
        Assert.Equal(0, planet.Stock("goods"));
        // Rien n'est produit et 8 000 sont demandés : le prix monte au plafond.
        Assert.Equal(MarketSystem.MaxPrice, planet.Prices["meal"]);
        Assert.Contains(journal.Events, e => e.Type == "Consumed:goods" && e.Values[0] == 800 && e.Values[1] == 0);
    }

    [Theory]
    [InlineData(5, 1000)]   // 5 équipes servent 10 000 habitants par shift (n° 1945)
    [InlineData(4, 800)]
    [InlineData(6, 1000)]
    [InlineData(0, 0)]
    public void Services_cover_the_inhabitants_on_the_spot(int teams, int served)
    {
        var world = Tranche2();
        var planet = world.Planet("b1-prime");
        planet.Buildings.Single(b => b.Kind == "center").Teams = teams;
        var journal = Run(world, 1);
        int index = world.Planets.TakeWhile(p => p != planet).Count();
        var covered = journal.Events.Where(e => e.Type == "Consumed:service" && e.Source == index).ToList();
        Assert.Equal(10, covered.Count);
        Assert.All(covered, e => Assert.Equal([1000, served], e.Values));
        // Ni stock, ni prix, ni convoi : ce qui n'est pas consommé dans le cycle est perdu (n° 1946).
        Assert.All(world.Planets, p => Assert.False(p.Stocks.ContainsKey("service") || p.Prices.ContainsKey("service")));
        Assert.DoesNotContain(world.Shipments, s => s.Resource == "service");
    }

    [Fact]
    public void A_resource_goes_from_the_cheapest_planet_to_the_dearest_and_is_paid_at_departure()
    {
        var world = Tranche2();
        long money = world.Nations.Sum(n => n.Money);

        var journal = Run(world, 1);

        var a = world.Planet("a1-prime");
        var b = world.Planet("b1-prime");
        var shipped = journal.Events.Single(e => e.Type == "TradeShipped:organic");
        Assert.True(a.Prices["organic"] < b.Prices["organic"]);
        Assert.Equal((0, 1), (shipped.Source, shipped.Target));

        // Payé au départ : quantité × valeur × prix du vendeur, et l'argent ne se crée pas.
        long quantity = (long)shipped.Values[0];
        Assert.Equal(quantity * 50_000 * a.Prices["organic"] / 100_000_000, (long)shipped.Values[3]);
        Assert.Equal(money, world.Nations.Sum(n => n.Money));
        double Paid(Func<BattleEvent, bool> match) => journal.Events
            .Where(e => e.Type.StartsWith("TradeShipped", StringComparison.Ordinal) && match(e)).Sum(e => e.Values[3]);
        Assert.Equal(10_000 + Paid(e => e.Source == 0) - Paid(e => e.Target == 0), world.Nation("nation-a").Money);

        // La cargaison arrive après le trajet, sans convoi sur la carte.
        int trip = RoutePlanner.Plan(world, "a1", "b1", 1).Sum(leg => leg.Cycles);
        var shipment = world.Shipments.Single(s => s.Resource == "organic");
        Assert.Equal(9 + trip, shipment.Arrival);
        var later = Run(world, 3, first: 10);
        Assert.DoesNotContain(world.Shipments, s => s == shipment);
        Assert.Contains(later.Events, e => e.Type == "TradeArrived:organic" && e.Impulse == shipment.Arrival && (long)e.Values[0] == quantity);
    }

    [Fact]
    public void A_shipment_is_delivered_at_its_arrival_cycle()
    {
        var world = Tranche2();
        foreach (var planet in world.Planets) { planet.Buildings.Clear(); planet.Inhabitants = 0; }
        world.Shipments.Add(new Shipment("kit", 500, "a1-prime", "b1-prime", 12));

        var journal = Run(world, 1);
        Assert.Equal(0, world.Planet("b1-prime").Stock("kit"));
        Run(world, 1, first: 10);
        Assert.Equal(500, world.Planet("b1-prime").Stock("kit"));
        Assert.Empty(world.Shipments);
        Assert.DoesNotContain(journal.Events, e => e.Type.StartsWith("TradeArrived", StringComparison.Ordinal));
    }

    [Fact]
    public void The_export_and_import_shares_act_as_the_trade_agreement()
    {
        // Aucune part d'export chez A : rien ne sort.
        var closed = Tranche2();
        closed.Nation("nation-a").ExportShare = 0;
        Assert.DoesNotContain(Run(closed, 1).Events, e => e.Type.StartsWith("TradeShipped", StringComparison.Ordinal) && e.Source == 0);

        // Aucune part d'import chez B : rien n'entre.
        var shut = Tranche2();
        shut.Nation("nation-b").ImportShare = 0;
        Assert.DoesNotContain(Run(shut, 1).Events, e => e.Type.StartsWith("TradeShipped", StringComparison.Ordinal) && e.Target == 1);

        // Une part d'import plus faible réduit la cargaison.
        var open = Tranche2();
        var narrow = Tranche2();
        narrow.Nation("nation-b").ImportShare = 5;
        double Organic(World w) => Run(w, 1).Events.Where(e => e.Type == "TradeShipped:organic" && e.Target == 1).Sum(e => e.Values[0]);
        Assert.True(Organic(narrow) < Organic(open));
    }

    [Fact]
    public void Freight_and_treasury_bound_a_trade()
    {
        var poor = Tranche2();
        poor.Nation("nation-b").Money = 0;
        Assert.DoesNotContain(Run(poor, 1).Events, e => e.Type.StartsWith("TradeShipped", StringComparison.Ordinal) && e.Target == 1);

        var docked = Tranche2();
        docked.Planet("b1-prime").Buildings.RemoveAll(b => b.Kind == "spaceport");
        Assert.DoesNotContain(Run(docked, 1).Events, e => e.Type.StartsWith("TradeShipped", StringComparison.Ordinal) && (e.Source == 1 || e.Target == 1));
    }

    /// <summary>
    /// Les trois mineures (rangs 2 à 4) ont des repas à vendre ; A (rang 0) et B (rang 1) en manquent, B le plus.
    /// </summary>
    private static World MealsForSale()
    {
        var world = Tranche2();
        foreach (var planet in world.Planets)
        {
            planet.Buildings.RemoveAll(b => b.Kind != "spaceport");
            planet.Stocks.Clear();
            planet.AddOffer("meal", planet.System[0] == 'c' ? 20_000 : planet.Id == "a1-prime" ? 4_000 : 0);
            if (planet.System[0] == 'c') planet.Stocks["meal"] = 12_000;
        }
        return world;
    }

    private static List<BattleEvent> Meals(World world) => [.. Run(world, 1).Events.Where(e => e.Type == "TradeShipped:meal")];

    [Fact]
    public void The_dearest_planet_is_served_first_by_the_nearest_of_the_cheapest()
    {
        var trades = Meals(MealsForSale());
        // Prix égaux chez les trois mineures : c1 est à 13 cycles de b1, c3 à 10 (n° 1956).
        Assert.Equal(1, trades[0].Target);
        Assert.Equal(4, trades[0].Source);
        Assert.Contains(trades, e => e.Target == 0);
        // Chaque acheteuse reste dans sa part d'import : la moitié de sa demande du shift.
        Assert.True(trades.Where(e => e.Target == 1).Sum(e => e.Values[0]) <= 5_000);
    }

    [Fact]
    public void A_blocked_pair_lets_the_next_one_trade()
    {
        var world = MealsForSale();
        world.Nation("nation-b").ImportShare = 0;
        world.Nation("mineure-3").ExportShare = 0;
        var trades = Meals(world);
        // B, la plus chère, n'achète pas et c3 ne vend pas : A est servie par les deux autres.
        Assert.NotEmpty(trades);
        Assert.All(trades, e => Assert.Equal(0, e.Target));
        Assert.DoesNotContain(trades, e => e.Source == 4);
    }

    [Fact]
    public void The_export_share_is_split_between_all_the_buyers()
    {
        var world = MealsForSale();
        foreach (var planet in world.Planets.Where(p => p.System is "c2" or "c3")) planet.Stocks.Clear();
        world.Nation("mineure-1").ExportShare = 10;
        // Excédent de c1 : 12 000 − 2 000 mangés − 2 000 de demande, dont 10 % partent, quel que soit le nombre d'acheteuses.
        Assert.Equal(800, Meals(world).Where(e => e.Source == 2).Sum(e => e.Values[0]));
    }

    [Fact]
    public void The_market_survives_a_save_in_the_middle_of_a_shift()
    {
        var straight = Tranche2();
        Run(straight, 3);

        var world = Tranche2();
        var production = new ProductionSystem(world, Defs);
        var market = new MarketSystem(world, Defs);
        var journal = new BattleJournal();
        for (long cycle = 0; cycle < 14; cycle++)
        {
            production.RunCycle(cycle, journal, _ => { });
            market.RunCycle(cycle, journal, _ => { });
            world.Cycle = cycle + 1;
        }
        var loaded = SituationLoader.Parse(SituationLoader.Save(world));
        production = new ProductionSystem(loaded, Defs);
        market = new MarketSystem(loaded, Defs);
        for (long cycle = 14; cycle < 30; cycle++)
        {
            production.RunCycle(cycle, journal, _ => { });
            market.RunCycle(cycle, journal, _ => { });
            loaded.Cycle = cycle + 1;
        }
        Assert.Equal(SituationLoader.Save(straight), SituationLoader.Save(loaded));
    }
}
