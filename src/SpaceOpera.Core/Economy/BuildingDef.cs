namespace SpaceOpera.Core.Economy;

/// <summary>Ce dont dépend le rendement d'une centrale renouvelable : le soleil ou le vent du lieu (n° 1849, 1914).</summary>
public enum ClimateSource { None, Sun, Wind }

/// <summary>
/// Fiche d'un édifice producteur (data/buildings.json). Les quantités sont données par équipe et par shift, à la
/// technologie 0 (n° 1333, 1336) ; ce sont des valeurs de départ.
/// </summary>
public sealed record BuildingDef(string Id, string Name)
{
    /// <summary>Matières consommées, par ressource.</summary>
    public SortedDictionary<string, int> Inputs { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Produits, par ressource. La ressource « energy » alimente la grille de la planète au lieu d'un stock.</summary>
    public SortedDictionary<string, int> Outputs { get; init; } = new(StringComparer.Ordinal);
    /// <summary>L'édifice tire sa production d'un gisement, qui s'épuise (n° 1529).</summary>
    public bool UsesDeposit { get; init; }
    /// <summary>L'édifice dépend de la fertilité de son district (n° 1586).</summary>
    public bool UsesFertility { get; init; }

    /// <summary>Énergie que demande la recette, par équipe et par shift (n° 1336), en plus de la consommation de base.</summary>
    public int Energy { get; init; }
    /// <summary>Fret d'un spatioport ou du quai d'une base coloniale : unités déplacées par équipe et par shift (n° 1342, 1942).</summary>
    public int Freight { get; init; }

    /// <summary>Marins qu'une équipe d'école forme à la fois : l'arsenal spécialisé en formation (n° 1292, 1937).</summary>
    public int CrewPlaces { get; init; }

    /// <summary>Indice du lieu qui entre dans le MOD de l'édifice : soleil pour une centrale solaire, vent pour une éolienne (n° 1914).</summary>
    public ClimateSource Climate { get; init; }

    public bool GivesEnergy => Outputs.ContainsKey(ProductionSystem.Energy);
    /// <summary>Une centrale ne fait que de l'énergie et n'en demande pas. La base coloniale, elle, produit et consomme (n° 1942).</summary>
    public bool IsPowerPlant => GivesEnergy && Outputs.Count == 1;
}
