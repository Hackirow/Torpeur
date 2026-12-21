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
            foreach (var p in layout.Components)
            {
                if (!catalog.Components.TryGetValue(p.ComponentId, out var m))
                {
                    yield return $"{design.Id} : composant inconnu {p.ComponentId}";
                    continue;
                }
                used += m.Volume * p.Count;
                bool isWeapon = m.EffectsOf<WeaponMount>().Any();
                if (isWeapon && !(design.IsStation ? sector != Sector.Core && (p.Mount ?? Mount.Flank) == Mount.Flank : MountFits(sector, p.Mount)))
                    yield return $"{design.Id} : montage {p.Mount?.ToString() ?? "absent"} impossible en {sector} pour {p.ComponentId}";
                if (catalog.Weapons.Count > 0)
                    foreach (var w in m.EffectsOf<WeaponMount>())
                        if (!catalog.Weapons.ContainsKey(w.WeaponId))
                            yield return $"{design.Id} : arme inconnue {w.WeaponId} pour {p.ComponentId}";
                if (!isWeapon && p.Mount is not null)
                    yield return $"{design.Id} : {p.ComponentId} n'est pas une arme et ne prend pas de montage";
            }
            // Un secteur peut garder des cases libres, marge laissée à l'équilibrage (JB, 16/12) ; il ne peut pas déborder.
            if (used > layout.Cells)
                yield return $"{design.Id} : le secteur {sector} occupe {used} cases pour un budget de {layout.Cells}";
        }

        if (design.Hangar is { } hangar)
        {
            int slots = design.Sectors.Values.SelectMany(l => l.Components)
                .Sum(p => catalog.Components.TryGetValue(p.ComponentId, out var m) ? m.EffectsOf<Bay>().Sum(b => b.Slots) * p.Count : 0);
            int used = 0;
            foreach (var (id, count) in hangar)
            {
                if (!catalog.Parasites.TryGetValue(id, out var parasite)) { yield return $"{design.Id} : parasite inconnu {id}"; continue; }
                used += parasite.BaySlots * count;
            }
            if (used > slots) yield return $"{design.Id} : {used} places de parasites pour {slots} places en baie";
        }

        foreach (var issue in ValidateStation(design, catalog)) yield return issue;
        foreach (var issue in ValidateFavored(design, catalog)) yield return issue;

        var stats = DesignStats.Compute(design, catalog);
        if (stats.Crew > stats.CommandCapacity)
            yield return $"{design.Id} : équipage {stats.Crew} pour une capacité de pont de {stats.CommandCapacity}";
        if (stats.HyperMaxMass is { } max && stats.Mass > max)
            yield return $"{design.Id} : masse {stats.Mass} au-delà des {max} que supporte le distorpeur";
    }

    /// <summary>
    /// Station (n° 671, 756, 1367) : une classe Bastion, Fort ou Citadelle, un moteur de station au cœur, pas de propulsion ni de distorpeur,
    /// trois flancs A, B, C et un cœur. Inversement, seule une station a une classe de station.
    /// </summary>
    /// <summary>Part minimale de l'arme de prédilection dans le volume des armes (n° 1617).</summary>
    public const double FavoredMinShare = 0.5;

    /// <summary>Part minimale de chacune des deux autres familles (n° 1617).</summary>
    public const double OtherMinShare = 0.25;

    /// <summary>Volume d'armes par famille ; les torpilles comptent avec les lanceurs (Retenu CODE).</summary>
    public static IReadOnlyDictionary<WeaponFamily, int> WeaponVolumes(ShipDesign design, Catalog catalog)
    {
        var volumes = new Dictionary<WeaponFamily, int> { [WeaponFamily.Cannon] = 0, [WeaponFamily.Ray] = 0, [WeaponFamily.Launcher] = 0 };
        foreach (var layout in design.Sectors.Values)
            foreach (var p in layout.Components)
            {
                if (!catalog.Components.TryGetValue(p.ComponentId, out var m)) continue;
                var mount = m.EffectsOf<WeaponMount>().FirstOrDefault();
                if (mount is null || !catalog.Weapons.TryGetValue(mount.WeaponId, out var weapon)) continue;
                var family = weapon.Family == WeaponFamily.Torpedo ? WeaponFamily.Launcher : weapon.Family;
                volumes[family] += m.Volume * p.Count;
            }
        return volumes;
    }

    /// <summary>
    /// Arme de prédilection (n° 1617, précise 778) : une classe qui la déclare lui donne au moins la moitié du volume de
    /// ses armes, et au moins un quart à chacune des deux autres familles (50/25/25). Une doctrine de nation change la
    /// famille de prédilection du plan (croiseurs canonniers…), pas la règle. Les plans sans prédilection déclarée
    /// (patrouilleurs, porteurs, stations) ne sont pas contrôlés.
    /// </summary>
    public static IEnumerable<string> ValidateFavored(ShipDesign design, Catalog catalog)
    {
        if (design.Favored is not { } favored) yield break;
        var volumes = WeaponVolumes(design, catalog);
        int total = volumes.Values.Sum();
        if (total == 0) { yield return $"{design.Id} : arme de prédilection {favored} sans aucune arme"; yield break; }
        foreach (var (family, volume) in volumes.OrderBy(kv => kv.Key))
        {
            double min = family == favored ? FavoredMinShare : OtherMinShare;
            if (volume < min * total)
                yield return $"{design.Id} : {family} occupe {volume} sur {total} du volume des armes, moins que {min:P0} (n° 1617)";
        }
    }

    public static IEnumerable<string> ValidateStation(ShipDesign design, Catalog catalog)
    {
        if (!design.IsStation)
        {
            if (design.Station is not null) yield return $"{design.Id} : classe de station sur une coque {design.Hull}";
            if (design.Sectors.Values.SelectMany(l => l.Components).Any(p => catalog.Component(p.ComponentId).EffectsOf<StationDrive>().Any()))
                yield return $"{design.Id} : un moteur de station sur une coque {design.Hull}";
            yield break;
        }
        if (design.Station is null) yield return $"{design.Id} : station sans classe (Bastion, Fort ou Citadelle)";
        var modules = design.Sectors.Values.SelectMany(l => l.Components).Select(p => catalog.Component(p.ComponentId)).ToList();
        if (modules.Any(m => m.EffectsOf<Thrust>().Any())) yield return $"{design.Id} : une station n'a pas de propulseur";
        if (modules.Any(m => m.EffectsOf<HyperDrive>().Any())) yield return $"{design.Id} : une station n'a pas de distorpeur";
        // N° 756 : le cœur de toute station contient un moteur dédié.
        if (!design.Sectors.TryGetValue(Sector.Core, out var core) || !core.Components.Any(p => catalog.Component(p.ComponentId).EffectsOf<StationDrive>().Any()))
            yield return $"{design.Id} : pas de moteur de station au cœur";
        // N° 1367 : trois flancs et un cœur, rien d'autre ; le déflecteur de flanc est permis, pas imposé.
        foreach (var flank in Stations.Flanks)
            if (!design.Sectors.ContainsKey(flank))
                yield return $"{design.Id} : pas de {Stations.FlankName(flank).ToLowerInvariant()}";
        if (design.Sectors.ContainsKey(Sector.Stern))
            yield return $"{design.Id} : une station n'a que trois flancs et un cœur";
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
        foreach (var error in ValidateStrikeRadius(catalog)) yield return error;
    }

    /// <summary>Rapport minimal entre le rayon de frappe d'un bombardier et la plus longue portée de bord (n° 1659).</summary>
    public const double BomberReachFactor = 2;

    /// <summary>
    /// N° 1659 : à niveau technologique égal, le rayon de frappe d'un bombardier vaut au moins deux fois la plus longue
    /// portée d'une arme de bord. Les armes de bord sont celles qu'aucun parasite n'emporte, hors torpilles (courte portée).
    /// Tant que le catalogue n'a qu'un niveau, la règle porte sur tout le catalogue.
    /// </summary>
    public static IEnumerable<string> ValidateStrikeRadius(Catalog catalog)
    {
        var carried = catalog.Parasites.Values.SelectMany(p => p.WeaponIds).ToHashSet(StringComparer.Ordinal);
        var shipboard = catalog.Weapons.Values.Where(w => !w.IsShortRange && !carried.Contains(w.Id)).ToList();
        if (shipboard.Count == 0) yield break;
        double longest = shipboard.Max(w => w.Range);
        foreach (var p in catalog.Parasites.Values.Where(p => p.Role == ParasiteRole.Bomber).OrderBy(p => p.Id, StringComparer.Ordinal))
            if (p.StrikeRadius < BomberReachFactor * longest)
                yield return $"{p.Id} : rayon de frappe {p.StrikeRadius:0} cases, il faut au moins {BomberReachFactor * longest:0} (deux fois la portée de bord la plus longue, n° 1659)";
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
