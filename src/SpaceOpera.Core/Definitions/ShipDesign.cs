namespace SpaceOpera.Core.Definitions;

/// <summary>Placement d'un module dans un secteur. <see cref="Mount"/> n'a de sens que pour une arme.</summary>
public sealed record ComponentPlacement(string ComponentId, int Count = 1, Mount? Mount = null);

public sealed record SectorLayout(int Cells, int Armor, IReadOnlyList<ComponentPlacement> Components);

/// <summary>
/// Un modèle ne stocke que les choix de conception ; le reste est calculé (n° 78).
/// <see cref="Hangar"/> : parasites embarqués par modèle (identifiant → nombre).
/// <see cref="Station"/> : classe de station (n° 671), seulement pour la coque <see cref="HullCategory.Station"/>.
/// <see cref="Favored"/> : famille d'armes de prédilection de la classe (n° 778), qui règle la distance de combat
/// voulue ; sans elle, la famille la plus puissante du modèle.
/// </summary>
public sealed record ShipDesign(
    string Id,
    HullCategory Hull,
    IReadOnlyDictionary<Sector, SectorLayout> Sectors,
    IReadOnlyDictionary<string, int>? Hangar = null,
    StationClass? Station = null,
    WeaponFamily? Favored = null)
{
    public int Cells => Sectors.Values.Sum(s => s.Cells);
    public bool IsStation => Hull == HullCategory.Station;
}
