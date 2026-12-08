namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;

/// <summary>Ensemble des définitions chargées et validées.</summary>
public sealed class Catalog
{
    public required IReadOnlyDictionary<string, ModuleDef> Modules { get; init; }
    public required IReadOnlyDictionary<string, ShipDesign> Designs { get; init; }
    public IReadOnlyDictionary<string, WeaponDef> Weapons { get; init; } = new Dictionary<string, WeaponDef>();
    public IReadOnlyDictionary<string, MissileDef> Missiles { get; init; } = new Dictionary<string, MissileDef>();
    public IReadOnlyDictionary<string, ParasiteDef> Parasites { get; init; } = new Dictionary<string, ParasiteDef>();

    public ModuleDef Module(string id) =>
        Modules.TryGetValue(id, out var m) ? m : throw new KeyNotFoundException($"Module inconnu : {id}");

    public WeaponDef Weapon(string id) =>
        Weapons.TryGetValue(id, out var w) ? w : throw new KeyNotFoundException($"Arme inconnue : {id}");

    public MissileDef Missile(string id) =>
        Missiles.TryGetValue(id, out var m) ? m : throw new KeyNotFoundException($"Missile inconnu : {id}");

    public ParasiteDef Parasite(string id) =>
        Parasites.TryGetValue(id, out var p) ? p : throw new KeyNotFoundException($"Parasite inconnu : {id}");
}
