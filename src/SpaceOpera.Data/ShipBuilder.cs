namespace SpaceOpera.Data;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>Instancie un vaisseau de bataille à partir d'un plan du catalogue.</summary>
public static class ShipBuilder
{
    public static ShipState Create(Catalog catalog, int id, int side, int squadron, string designId, Vec2 position, double heading)
    {
        var design = catalog.Designs[designId];
        var stats = DesignStats.Compute(design, catalog);
        var ship = new ShipState
        {
            Id = new ShipId(id), Side = new SideId(side), Squadron = new SquadronId(squadron), Design = design,
            Hex = Hex.FromPlane(position), Facing = design.IsStation ? Stations.Facing : Hex.FaceOfAngle(heading), Mass = stats.Mass, Points = (int)Math.Round(stats.Points),
            Components = ComponentState.FromDesign(design, catalog.Component, catalog.Weapons.Count > 0 ? catalog.Weapon : null,
                catalog.Missiles.Count > 0 ? catalog.Missile : null),
        };
        ship.ResetShields();
        foreach (var (parasiteId, count) in (design.Hangar ?? new Dictionary<string, int>()).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
            var def = catalog.Parasite(parasiteId);
            ship.Hangar.Add(new HangarEntry { Def = def, Weapons = [.. def.WeaponIds.Select(catalog.Weapon)], Ready = count });
        }
        return ship;
    }
}
