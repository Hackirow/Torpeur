namespace SpaceOpera.Core.Definitions;

/// <summary>Placement d'un module dans un secteur. <see cref="Mount"/> n'a de sens que pour une arme.</summary>
public sealed record ModulePlacement(string ModuleId, int Count = 1, Mount? Mount = null);

public sealed record SectorLayout(int Cells, int Armor, IReadOnlyList<ModulePlacement> Modules);

/// <summary>Un modèle ne stocke que les choix de conception ; le reste est calculé (n° 78).</summary>
public sealed record ShipDesign(
    string Id,
    HullCategory Hull,
    IReadOnlyDictionary<Sector, SectorLayout> Sectors)
{
    public int Cells => Sectors.Values.Sum(s => s.Cells);
}
