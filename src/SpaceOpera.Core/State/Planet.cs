namespace SpaceOpera.Core.State;

/// <summary>
/// Gisement d'un édifice d'extraction (n° 1529) : un stock, la réserve qui s'épuise, et un taux sur 100, sa pureté.
/// </summary>
public sealed class Deposit
{
    public long Stock { get; set; }
    public int Rate { get; set; } = 100;
}

/// <summary>
/// Édifice monté sur une planète (n° 1266). Sa sorte renvoie à sa fiche (data/buildings.json). Il produit selon ses
/// équipes pourvues, de 100 travailleurs chacune (n° 1276, 1319).
/// </summary>
public sealed class Building
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public int Teams { get; set; }
    /// <summary>Gisement exploité, pour une mine, un extracteur ou un puits.</summary>
    public Deposit? Deposit { get; init; }
    /// <summary>Fertilité du district, sur 100, pour une ferme (n° 1586).</summary>
    public int? Fertility { get; set; }
    /// <summary>MOD de la formule (n° 1528), sur 100 : voisinage et complexe, de 0 à 200. 100 tant qu'ils ne sont pas codés.</summary>
    public int Modifier { get; set; } = 100;
    /// <summary>Taux d'approvisionnement du dernier cycle joué, sur 100 : sert à ne signaler une pénurie qu'à son apparition.</summary>
    public int LastSupply { get; set; } = 100;
}

/// <summary>
/// Planète d'un système, avec ses édifices et ses stocks par ressource (identifiants du glossaire : mineral, gas,
/// fluid, organic, meal, ration, ammo, ordnance, condensate, goods, kit). Les stocks sont triés par identifiant.
/// </summary>
public sealed class Planet
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string System { get; init; }
    /// <summary>Élément du système que la planète occupe (identifiant d'un <see cref="State.Body"/>), ou null s'il n'est pas dit.</summary>
    public string? Body { get; init; }
    public List<Building> Buildings { get; init; } = [];
    public SortedDictionary<string, long> Stocks { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Habitants de la planète. En tranche 2, un simple nombre, sans blocs ni strates (n° 1840).</summary>
    public long Inhabitants { get; set; }
    /// <summary>Services rendus pendant le cycle en cours, consommés dans le même cycle ou perdus (n° 1946).</summary>
    public long Services { get; set; }
    /// <summary>Prix de chaque ressource, sur 100, fixé à la fin du dernier shift (n° 1967).</summary>
    public SortedDictionary<string, int> Prices { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Offre du shift en cours : ce que les édifices ont produit depuis son début.</summary>
    public SortedDictionary<string, long> Offer { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Demande du shift en cours : ce que les édifices et les habitants ont voulu consommer.</summary>
    public SortedDictionary<string, long> Demand { get; init; } = new(StringComparer.Ordinal);

    public long Stock(string resource) => Stocks.GetValueOrDefault(resource);

    public void Add(string resource, long quantity) => Stocks[resource] = Stock(resource) + quantity;

    public void AddOffer(string resource, long quantity) => Offer[resource] = Offer.GetValueOrDefault(resource) + quantity;

    public void AddDemand(string resource, long quantity) => Demand[resource] = Demand.GetValueOrDefault(resource) + quantity;
}

/// <summary>
/// Cargaison en route entre deux planètes (n° 1838) : payée au départ, livrée au cycle d'arrivée. En tranche 2, elle
/// n'a pas de convoi sur la carte.
/// </summary>
public sealed record Shipment(string Resource, long Quantity, string From, string To, long Arrival);
