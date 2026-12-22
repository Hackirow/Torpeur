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
    public List<Building> Buildings { get; init; } = [];
    public SortedDictionary<string, long> Stocks { get; init; } = new(StringComparer.Ordinal);

    public long Stock(string resource) => Stocks.GetValueOrDefault(resource);

    public void Add(string resource, long quantity) => Stocks[resource] = Stock(resource) + quantity;
}
