namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;

/// <summary>Ensemble des définitions chargées et validées.</summary>
public sealed class Catalog
{
    public required IReadOnlyDictionary<string, ModuleDef> Modules { get; init; }
    public required IReadOnlyDictionary<string, ShipDesign> Designs { get; init; }
    public IReadOnlyDictionary<string, WeaponDef> Weapons { get; init; } = new Dictionary<string, WeaponDef>();

    public ModuleDef Module(string id) =>
        Modules.TryGetValue(id, out var m) ? m : throw new KeyNotFoundException($"Module inconnu : {id}");

    public WeaponDef Weapon(string id) =>
        Weapons.TryGetValue(id, out var w) ? w : throw new KeyNotFoundException($"Arme inconnue : {id}");
}
