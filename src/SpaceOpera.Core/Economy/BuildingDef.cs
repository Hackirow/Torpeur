namespace SpaceOpera.Core.Economy;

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
    /// <summary>Fret d'un spatioport : unités déplacées par équipe et par shift (n° 1342).</summary>
    public int Freight { get; init; }

    public bool IsPowerPlant => Outputs.ContainsKey(ProductionSystem.Energy);
}
