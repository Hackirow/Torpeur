namespace SpaceOpera.Core.Economy;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Marché et commerce, troisième des sept systèmes de cycle (n° 1818). À chaque cycle, les cargaisons arrivées sont
/// livrées et les habitants consomment. À la fin de chaque shift :
/// <list type="number">
/// <item>le prix de chaque ressource se rapproche, sur chaque planète, de celui que son stock appelle (n° 1967) ;</item>
/// <item>chaque ressource sert les planètes de la plus chère à la moins chère, chacune auprès de la vendeuse la moins
/// chère (n° 1956), dans la limite des parts d'export et d'import des deux nations et du fret (n° 1838) ;</item>
/// <item>l'acheteur paie au départ : quantité × valeur × prix du vendeur (n° 1839).</item>
/// </list>
/// Tout est en entiers. Les services se consomment sur place : ils n'ont ni prix ni échange (n° 1946).
/// </summary>
public sealed class MarketSystem : ICycleSystem
{
    public const string Meal = "meal";
    public const string Goods = "goods";
    public const int BasePrice = 100;
    public const int PriceSwing = 75;
    public const int MinPrice = 25;
    public const int MaxPrice = 175;
    /// <summary>Le plus grand écart de prix d'un shift au suivant (n° 1967).</summary>
    public const int PriceStep = 10;

    /// <summary>Ce qu'un habitant consomme par shift : 1 repas (n° 1338) et 1 bien (n° 1339).</summary>
    private static readonly string[] Needs = [Meal, Goods];

    private readonly World _world;
    private readonly IReadOnlyDictionary<string, BuildingDef> _defs;
    private readonly MarketRules _rules;
    private readonly SortedDictionary<string, long> _values;

    public MarketSystem(World world, IReadOnlyDictionary<string, BuildingDef> defs, MarketRules rules)
    {
        _rules = rules;
        _world = world;
        _defs = defs;
        _values = ResourceValue.Of(defs);
    }

    public string Name => "Market";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        Deliver(cycle, journal);
        Consume(cycle, journal);
        if ((cycle + 1) % UniversalClock.CyclesPerShift != 0) return;

        foreach (var planet in _world.Planets) SetPrices(planet, cycle, journal);
        Trade(cycle, journal);
        foreach (var planet in _world.Planets)
        {
            planet.Offer.Clear();
            planet.Demand.Clear();
        }
    }

    /// <summary>
    /// Prix que le stock appelle, sur 100 : 100 + 75 × (réserve − stock) ÷ la plus grande des deux, de 25 à 175
    /// (n° 1967). Un stock égal à la réserve donne 100 ; un entrepôt vide, le plafond.
    /// </summary>
    public static int TargetPrice(long reserve, long stock)
    {
        long larger = Math.Max(reserve, stock);
        if (larger <= 0) return BasePrice;
        return (int)Math.Clamp(BasePrice + PriceSwing * (reserve - stock) / larger, MinPrice, MaxPrice);
    }

    /// <summary>Prix du shift : l'ancien, rapproché du prix visé de 10 au plus.</summary>
    public static int NextPrice(int previous, int target) => Math.Clamp(target, previous - PriceStep, previous + PriceStep);

    private void Deliver(long cycle, BattleJournal journal)
    {
        foreach (var shipment in _world.Shipments.Where(s => s.Arrival <= cycle).ToList())
        {
            _world.Planet(shipment.To).Add(shipment.Resource, shipment.Quantity);
            _world.Shipments.Remove(shipment);
            journal.Add(Int(cycle), Name, "TradeArrived:" + shipment.Resource, Index(shipment.From), Index(shipment.To), null, shipment.Quantity);
        }
    }

    private void Consume(long cycle, BattleJournal journal)
    {
        for (int p = 0; p < _world.Planets.Count; p++)
        {
            var planet = _world.Planets[p];
            long need = planet.Inhabitants / UniversalClock.CyclesPerShift;
            if (need <= 0) continue;
            foreach (string resource in Needs)
            {
                long eaten = Math.Min(need, planet.Stock(resource));
                planet.Add(resource, -eaten);
                planet.AddDemand(resource, need);
                journal.Add(Int(cycle), Name, "Consumed:" + resource, p, -1, null, need, eaten);
            }
            // Un service par habitant et par shift (n° 1840, 1945), rendu sur place : il n'a ni stock, ni prix, ni fret.
            journal.Add(Int(cycle), Name, "Consumed:" + ProductionSystem.Service, p, -1, null, need, Math.Min(need, planet.Services));
        }
    }

    private void SetPrices(Planet planet, long cycle, BattleJournal journal)
    {
        // Une ressource déjà cotée l'est encore sans flux ce shift : personne n'en veut, donc son stock la fait baisser.
        foreach (string resource in planet.Prices.Keys.Union(planet.Offer.Keys).Union(planet.Demand.Keys).Order(StringComparer.Ordinal).ToList())
        {
            long offer = planet.Offer.GetValueOrDefault(resource), demand = planet.Demand.GetValueOrDefault(resource);
            long reserve = _rules.Reserve(resource, offer, demand), stock = planet.Stock(resource);
            // Une première cote part de 100, le prix d'un stock égal à la réserve.
            int price = NextPrice(planet.Prices.GetValueOrDefault(resource, BasePrice), TargetPrice(reserve, stock));
            planet.Prices[resource] = price;
            journal.Add(Int(cycle), Name, "PriceSet:" + resource, Index(planet.Id), -1, null, reserve, stock, price);
        }
    }

    private void Trade(long cycle, BattleJournal journal)
    {
        // Fret restant de chaque planète pour ce shift, partagé entre les ressources dans l'ordre de leur identifiant.
        var freight = _world.Planets.ToDictionary(p => p.Id, Freight, StringComparer.Ordinal);
        // Le revenu d'une nation est ce que ses ventes lui rapportent pendant le shift (n° 1868) : il repart de zéro.
        foreach (var nation in _world.Nations) nation.Revenue = 0;
        var resources = _world.Planets.SelectMany(p => p.Prices.Keys).Distinct().Order(StringComparer.Ordinal).ToList();

        foreach (string resource in resources)
        {
            if (_values.GetValueOrDefault(resource) <= 0) continue;
            var exportable = new Dictionary<string, long>(StringComparer.Ordinal);
            // Planètes tenues par une nation où la ressource a un prix ; à prix égal, l'ordre de la situation tranche.
            var priced = _world.Planets.Where(p => p.Prices.ContainsKey(resource) && Owner(p) is not null).ToList();

            // La plus chère est servie d'abord, auprès de la moins chère, la plus proche à prix égal (n° 1956).
            foreach (var buyer in priced.OrderByDescending(p => p.Prices[resource]).ToList())
            {
                // Une acheteuse ne fait pas venir ce qu'elle a déjà : il lui manque ce que son stock ne couvre pas de sa demande.
                long demand = buyer.Demand.GetValueOrDefault(resource);
                long lacking = Math.Max(0, demand - buyer.Stock(resource));
                // Part de sa demande que sa nation accepte d'acheter à l'étranger (n° 1838).
                long foreign = demand * Math.Clamp(Owner(buyer)!.ImportShare, 0, 100) / 100;
                if (lacking == 0) continue;

                var sellers = priced.Where(p => p.Prices[resource] < buyer.Prices[resource])
                    .OrderBy(p => p.Prices[resource]).ThenBy(p => Distance(p, buyer)).ToList();
                foreach (var seller in sellers)
                {
                    bool abroad = Owner(seller)!.Id != Owner(buyer)!.Id;
                    long sold = Sell(resource, seller, buyer, abroad ? Math.Min(lacking, foreign) : lacking, exportable, freight, cycle, journal);
                    lacking -= sold;
                    if (abroad) foreign -= sold;
                    if (lacking == 0) break;
                }
            }
        }
    }

    /// <summary>
    /// Une vente, bornée par ce qui est demandé, l'excédent de la vendeuse, le fret des deux planètes et, entre deux
    /// nations, la part d'export et le trésor de l'acheteuse. Rend la quantité vendue, 0 si la paire est bloquée.
    /// </summary>
    private long Sell(string resource, Planet seller, Planet buyer, long wanted, Dictionary<string, long> exportable,
        Dictionary<string, long> freight, long cycle, BattleJournal journal)
    {
        Nation from = Owner(seller)!, to = Owner(buyer)!;
        bool abroad = from.Id != to.Id;
        // L'excédent est ce qui dépasse la demande du shift de la vendeuse.
        long surplus = Math.Max(0, seller.Stock(resource) - seller.Demand.GetValueOrDefault(resource));
        long quantity = Math.Min(Math.Min(wanted, surplus), Math.Min(freight[seller.Id], freight[buyer.Id]));

        // Paiement : quantité × valeur × prix du vendeur (n° 1839). Pas de crédit : le trésor borne l'achat.
        long unitTimesScale = _values[resource] * seller.Prices[resource];
        long payment = 0;
        if (abroad)
        {
            // Part d'export de l'excédent du début de shift, partagée entre toutes les acheteuses étrangères.
            if (!exportable.TryGetValue(seller.Id, out long left)) left = surplus * Math.Clamp(from.ExportShare, 0, 100) / 100;
            long affordable = to.Money * BasePrice * ResourceValue.Scale / unitTimesScale;
            quantity = Math.Min(quantity, Math.Min(left, Math.Max(0, affordable)));
            payment = quantity * unitTimesScale / (BasePrice * ResourceValue.Scale);
            exportable[seller.Id] = left - Math.Max(0, quantity);
        }
        if (quantity <= 0) return 0;

        seller.Add(resource, -quantity);
        freight[seller.Id] -= quantity;
        freight[buyer.Id] -= quantity;
        from.Money += payment;
        from.Revenue += payment;
        to.Money -= payment;
        long arrival = cycle + Distance(seller, buyer);
        _world.Shipments.Add(new Shipment(resource, quantity, seller.Id, buyer.Id, arrival));
        journal.Add(Int(cycle), Name, "TradeShipped:" + resource, Index(seller.Id), Index(buyer.Id), null,
            quantity, seller.Prices[resource], buyer.Prices[resource], payment, arrival);
        return quantity;
    }

    /// <summary>Durée du trajet entre deux planètes, en cycles.</summary>
    private long Distance(Planet from, Planet to) => RoutePlanner.Plan(_world, from.System, to.System, 1).Sum(leg => leg.Cycles);

    /// <summary>Fret d'une planète par shift : celui de ses spatioports et du quai de sa base coloniale, par équipe (n° 1342, 1942).</summary>
    private long Freight(Planet planet) =>
        planet.Buildings.Sum(b => _defs.TryGetValue(b.Kind, out var def) ? (long)def.Freight * b.Teams : 0);

    private Nation? Owner(Planet planet) => _world.System(planet.System).Owner is { } owner ? _world.Nation(owner) : null;

    private int Index(string planet)
    {
        for (int i = 0; i < _world.Planets.Count; i++)
            if (_world.Planets[i].Id == planet) return i;
        return -1;
    }

    private static int Int(long cycle) => (int)Math.Min(int.MaxValue, cycle);
}
