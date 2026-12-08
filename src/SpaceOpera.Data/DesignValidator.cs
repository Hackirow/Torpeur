namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;

/// <summary>Règles de validation d'un modèle (onglet Spécification, « Définitions JSON »).</summary>
public static class DesignValidator
{
    public static IEnumerable<string> Validate(ShipDesign design, Catalog catalog)
    {
        foreach (var (sector, layout) in design.Sectors)
        {
            int used = 0;
            foreach (var p in layout.Modules)
            {
                if (!catalog.Modules.TryGetValue(p.ModuleId, out var m))
                {
                    yield return $"{design.Id} : module inconnu {p.ModuleId}";
                    continue;
                }
                used += m.Volume * p.Count;
                bool isWeapon = m.EffectsOf<WeaponMount>().Any();
                if (isWeapon && !MountFits(sector, p.Mount))
                    yield return $"{design.Id} : montage {p.Mount?.ToString() ?? "absent"} impossible en {sector} pour {p.ModuleId}";
                if (catalog.Weapons.Count > 0)
                    foreach (var w in m.EffectsOf<WeaponMount>())
                        if (!catalog.Weapons.ContainsKey(w.WeaponId))
                            yield return $"{design.Id} : arme inconnue {w.WeaponId} pour {p.ModuleId}";
                if (!isWeapon && p.Mount is not null)
                    yield return $"{design.Id} : {p.ModuleId} n'est pas une arme et ne prend pas de montage";
            }
            if (used != layout.Cells)
                yield return $"{design.Id} : le secteur {sector} occupe {used} cases pour un budget de {layout.Cells}";
        }

        if (design.Hangar is { } hangar)
        {
            int slots = design.Sectors.Values.SelectMany(l => l.Modules)
                .Sum(p => catalog.Modules.TryGetValue(p.ModuleId, out var m) ? m.EffectsOf<Bay>().Sum(b => b.Slots) * p.Count : 0);
            int used = 0;
            foreach (var (id, count) in hangar)
            {
                if (!catalog.Parasites.TryGetValue(id, out var parasite)) { yield return $"{design.Id} : parasite inconnu {id}"; continue; }
                used += parasite.BaySlots * count;
            }
            if (used > slots) yield return $"{design.Id} : {used} places de parasites pour {slots} places en baie";
        }

        var stats = DesignStats.Compute(design, catalog);
        if (stats.Crew > stats.CommandCapacity)
            yield return $"{design.Id} : équipage {stats.Crew} pour une capacité de pont de {stats.CommandCapacity}";
        if (stats.HyperMaxMass is { } max && stats.Mass > max)
            yield return $"{design.Id} : masse {stats.Mass} au-delà des {max} que supporte le distorpeur";
    }

    /// <summary>Références croisées : missile d'un lanceur, armes d'un parasite.</summary>
    public static IEnumerable<string> ValidateReferences(Catalog catalog)
    {
        foreach (var w in catalog.Weapons.Values)
            if (w.MissileId is { } missile && catalog.Missiles.Count > 0 && !catalog.Missiles.ContainsKey(missile))
                yield return $"{w.Id} : missile inconnu {missile}";
        foreach (var p in catalog.Parasites.Values)
            foreach (var weapon in p.WeaponIds)
                if (!catalog.Weapons.ContainsKey(weapon))
                    yield return $"{p.Id} : arme inconnue {weapon}";
    }

    /// <summary>Chasse en proue, retraite en poupe, flanc sur un flanc. Pas d'arme au cœur.</summary>
    public static bool MountFits(Sector sector, Mount? mount) => (sector, mount) switch
    {
        (Sector.Bow, Mount.Chase) => true,
        (Sector.Stern, Mount.Retreat) => true,
        (Sector.Port or Sector.Starboard, Mount.Flank) => true,
        _ => false,
    };
}
