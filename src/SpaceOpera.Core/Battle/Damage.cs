namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;

/// <summary>
/// Phase 8 : dégâts. Pour chaque coup au but, dans l'ordre des tirs : secteur touché selon l'angle d'arrivée (n° 291),
/// bouclier du flanc couvrant l'angle d'arrivée (n° 1052) puis armure du secteur touché (n° 292), puis chaque point restant détruit une case vivante du secteur, tirée au hasard.
/// Trois valeurs par arme (n° 783) : la perturbation use le bouclier, la pénétration réduit l'armure, la destruction
/// de coque fait les points qui détruisent des cases.
/// Avant chaque case, le cœur est atteint avec la probabilité cases détruites ÷ cases du secteur (n° 33).
/// </summary>
public static class Damage
{
    /// <summary>Profondeur maximale des explosions en chaîne, pour borner le calcul.</summary>
    public const int MaxChain = 8;

    public static void Apply(BattleState state, IReadOnlyList<PendingHit> hits, BattleJournal journal)
    {
        var byId = state.Ships.ToDictionary(s => s.Id);
        var counters = new Dictionary<ShipId, int>();
        foreach (var hit in hits)
        {
            var target = byId[hit.Target];
            if (target.Status == ShipStatus.Destroyed) continue;
            int n = counters.GetValueOrDefault(hit.Target);
            var rng = new RngStream(state.Seed, DrawPurpose.Damage, state.Impulse, hit.Target.Value * 1024 + Math.Min(n, 1023));
            counters[hit.Target] = n + 1;
            int before = target.LostPoints;
            Resolve(state, target, hit, ref rng, journal);
            // Pertes par paire de camps (n° 1832) : la valeur perdue par la cible revient au camp du tireur.
            var by = hit.BySide ?? (byId.TryGetValue(hit.Shooter, out var shooter) ? shooter.Side : target.Side);
            int lost = target.LostPoints - before;
            if (lost > 0 && by != target.Side)
                state.Losses[(target.Side.Value, by.Value)] = state.Losses.GetValueOrDefault((target.Side.Value, by.Value)) + lost;
        }
    }

    /// <summary>Bouclier : absorbe tout si la perturbation tient dans le stock ; sinon le stock tombe à 0 et seule la
    /// part excédentaire de la destruction de coque passe (arrondie au plus proche, n° 292, 783).</summary>
    public static int AfterShield(int hullDestruction, int shieldDisruption, ref int stock)
    {
        if (shieldDisruption <= 0 || stock <= 0) return hullDestruction;
        if (shieldDisruption <= stock) { stock -= shieldDisruption; return 0; }
        int excess = shieldDisruption - stock;
        stock = 0;
        return (2 * hullDestruction * excess + shieldDisruption) / (2 * shieldDisruption);
    }

    /// <summary>
    /// Armure : max(0, dégâts − max(0, armure − pénétration) ÷ 10), coup par coup. Armure et pénétration sont en base 100
    /// (n° 1436), la destruction reste en cases (n° 1438) : 10 points d'armure non percés arrêtent une case. Retenu (CODE) :
    /// l'écart est arrondi au plus proche, demi vers le haut.
    /// </summary>
    public static int AfterArmor(int damage, int armor, int penetration) =>
        Math.Max(0, damage - (Math.Max(0, armor - penetration) + BaseScale.Factor / 2) / BaseScale.Factor);

    private static void Resolve(BattleState state, ShipState target, PendingHit hit, ref RngStream rng, BattleJournal journal)
    {
        var from = hit.From;
        var sector = target.ExposedTo(from);
        // Déflecteur selon la face d'arrivée (n° 1360) : un vaisseau n'en porte qu'aux flancs, chacun sur ses 2 faces,
        // proue et poupe nues ; une station garde celui du flanc touché (n° 1367).
        Sector? shieldSide = target.Design.IsStation ? sector : HexArcs.ShieldSide(target.Hex, target.Facing, from);
        int before = shieldSide is { } ss ? target.ShieldOf(ss) : 0;
        // Station en rotation (n° 758) : le déflecteur n'est plein qu'à la fin du sixième de tour.
        int usable = StationRotation.IsRotating(target) ? before * StationRotation.ShieldSharePercent / 100 : before;
        int left = usable;
        int damage = AfterShield(hit.HullDestruction, hit.Weapon.ShieldDisruption, ref left);
        int stock = before - (usable - left);
        if (shieldSide is { } side) target.SetShield(side, stock);
        if (before != stock)
            journal.Add(state.Impulse, "Damage", "ShieldHit", hit.Shooter.Value, target.Id.Value, hit.Cause, (int)shieldSide!.Value, before - stock, stock);
        if (damage == 0) return;

        int armor = target.Design.Sectors.TryGetValue(sector, out var layout) ? layout.Armor : 0;
        int through = AfterArmor(damage, armor, hit.Weapon.Penetration);
        if (through < damage)
            journal.Add(state.Impulse, "Damage", "ArmorStopped", hit.Shooter.Value, target.Id.Value, hit.Cause, (int)sector, damage - through);
        for (int i = 0; i < through && target.Status != ShipStatus.Destroyed; i++)
            DestroyCell(state, target, sector, ref rng, journal, hit.Cause, chain: 0);
    }

    /// <summary>Détruit une case du secteur, ou du cœur si le coup y pénètre ou si le secteur est vide.</summary>
    public static void DestroyCell(BattleState state, ShipState target, Sector sector, ref RngStream rng, BattleJournal journal, EventId cause, int chain)
    {
        if (sector != Sector.Core)
        {
            int cells = target.Design.Sectors.TryGetValue(sector, out var layout) ? layout.Cells : 0;
            int destroyed = target.DestroyedCells.GetValueOrDefault(sector);
            bool empty = LiveCells(target, sector) == 0;
            if (empty || (cells > 0 && rng.NextBelow(cells) < destroyed))
            {
                journal.Add(state.Impulse, "Damage", "CorePenetration", -1, target.Id.Value, cause, (int)sector);
                sector = Sector.Core;
            }
        }

        int live = LiveCells(target, sector);
        if (live == 0)
        {
            // Plus aucune case au cœur : le vaisseau est détruit.
            target.Status = ShipStatus.Destroyed;
            journal.Add(state.Impulse, "Damage", "ShipDestroyed", -1, target.Id.Value, cause);
            return;
        }

        int pick = rng.NextBelow(live);
        ComponentState? module = null;
        int moduleIndex = -1;
        for (int i = 0; i < target.Components.Length; i++)
        {
            var m = target.Components[i];
            if (m.Sector != sector || m.CellsAlive == 0) continue;
            if (pick < m.CellsAlive) { module = m; moduleIndex = i; break; }
            pick -= m.CellsAlive;
        }

        bool wasFunctional = module!.Functional;
        module.CellsAlive--;
        target.DestroyedCells[sector] = target.DestroyedCells.GetValueOrDefault(sector) + 1;
        // Pertes d'équipage : postes ÷ volume par case, moitié tués, moitié blessés (P7).
        int loss = Math.Min(module.CrewPresent, module.Def.Volume == 0 ? 0 : (module.Def.Crew + module.Def.Volume - 1) / module.Def.Volume);
        int wounded = loss / 2;
        module.CrewPresent -= loss;
        module.CrewWounded += wounded;
        var cellEvent = journal.Add(state.Impulse, "Damage", "CellDestroyed", -1, target.Id.Value, cause, (int)sector, moduleIndex, loss - wounded, wounded);

        // Au-delà de la redondance, le module passe endommagé et ne fonctionne plus (n° 1054, 1056).
        if (wasFunctional && !module.Functional && module.CellsAlive > 0)
            journal.Add(state.Impulse, "Damage", "ComponentDamaged", -1, target.Id.Value, cellEvent, (int)sector, moduleIndex);
        if (!module.Functional && module.Def.Effects.OfType<Shield>().Any())
            target.SetShield(sector, Math.Min(target.ShieldOf(sector), target.ShieldCapacity(sector)));
        if (module.CellsAlive > 0) { CheckCore(state, target, sector, journal, cellEvent); return; }

        journal.Add(state.Impulse, "Damage", "ComponentDestroyed", -1, target.Id.Value, cellEvent, (int)sector, moduleIndex);
        if (module.Def.Volatile && chain < MaxChain) Explode(state, target, module, moduleIndex, ref rng, journal, cellEvent, chain);
        if (module.Def.EffectsOf<Bay>().Any() && chain < MaxChain) BayBlast(state, target, module, moduleIndex, ref rng, journal, cellEvent, chain);
        CheckCore(state, target, sector, journal, cellEvent);
    }

    /// <summary>Un module volatil qui passe détruit explose s'il contient quelque chose (n° 1055, remplace la probabilité
    /// stock ÷ capacité de P6) et inflige à son secteur, sans bouclier ni armure, 2 dégâts par emplacement plein, au prorata
    /// du remplissage (Retenu CODE). La règle ne dépend pas de l'échelle des unités de stock (rapport TEST n° 11).</summary>
    private static void Explode(BattleState state, ShipState target, ComponentState module, int moduleIndex, ref RngStream rng, BattleJournal journal, EventId cause, int chain)
    {
        int capacity = module.Def.EffectsOf<Storage>().Sum(s => s.Capacity);
        if (capacity == 0 || module.Stock == 0) return;
        int damage = 2 * module.Def.Volume * module.Stock / capacity;
        module.Stock = 0;
        module.Exploded = true;
        var e = journal.Add(state.Impulse, "Damage", "Explosion", -1, target.Id.Value, cause, (int)module.Sector, moduleIndex, damage);
        for (int i = 0; i < damage && target.Status != ShipStatus.Destroyed; i++)
            DestroyCell(state, target, module.Sector, ref rng, journal, e, chain + 1);
    }

    /// <summary>
    /// Baie volatile (n° 1703) : une baie détruite pendant un lancement ou un réarmement explose, 2 dégâts par place occupée
    /// dans son secteur, sans bouclier ni armure ; les parasites qui s'y réarment sont perdus. Les places occupées (d'abord
    /// celles des sorties de l'impulse, puis celles des réarmements) remplissent les baies non détruites dans l'ordre des
    /// modules (Retenu CODE). Les parasites déjà sortis ne sont pas perdus.
    /// </summary>
    private static void BayBlast(BattleState state, ShipState target, ComponentState bay, int bayIndex, ref RngStream rng, BattleJournal journal, EventId cause, int chain)
    {
        int launching = target.LaunchingPlaces;
        int total = launching + target.Hangar.Sum(h => h.Rearming.Count * h.Def.BaySlots);
        int before = 0;
        for (int i = 0; i < bayIndex; i++)
            if (!target.Components[i].Destroyed) before += target.Components[i].Def.EffectsOf<Bay>().Sum(b => b.Slots);
        int occupied = Math.Clamp(total - before, 0, bay.Def.EffectsOf<Bay>().Sum(b => b.Slots));
        if (occupied == 0) return;
        bay.Exploded = true;
        // Places de réarmement de cette baie : intersection de [before, before + occupied) avec [launching, total).
        int rearmPlaces = Math.Max(0, Math.Min(before + occupied, total) - Math.Max(before, launching));
        int lost = 0;
        foreach (var entry in target.Hangar.OrderBy(h => h.Def.Id, StringComparer.Ordinal))
            while (rearmPlaces > 0 && entry.Rearming.Count > 0 && entry.Def.BaySlots > 0)
            {
                entry.Rearming.RemoveAt(entry.Rearming.Count - 1);
                rearmPlaces -= entry.Def.BaySlots;
                lost++;
            }
        int damage = 2 * occupied;
        var e = journal.Add(state.Impulse, "Damage", "Explosion", -1, target.Id.Value, cause, (int)bay.Sector, bayIndex, damage);
        if (lost > 0) journal.Add(state.Impulse, "Damage", "ParasitesDestroyed", -1, target.Id.Value, e, (int)bay.Sector, bayIndex, lost);
        for (int i = 0; i < damage && target.Status != ShipStatus.Destroyed; i++)
            DestroyCell(state, target, bay.Sector, ref rng, journal, e, chain + 1);
    }

    /// <summary>Plus de case au cœur : détruit. Plus de réacteur vivant : épave (n° 48).</summary>
    private static void CheckCore(BattleState state, ShipState target, Sector sector, BattleJournal journal, EventId cause)
    {
        if (target.Status != ShipStatus.Active) return;
        if (LiveCells(target, Sector.Core) == 0 && target.Design.Sectors.ContainsKey(Sector.Core))
        {
            target.Status = ShipStatus.Destroyed;
            journal.Add(state.Impulse, "Damage", "ShipDestroyed", -1, target.Id.Value, cause);
        }
        else if (!target.Components.Any(m => !m.Destroyed && m.Def.EffectsOf<EnergyProduction>().Any()))
        {
            target.Status = ShipStatus.Wreck;
            journal.Add(state.Impulse, "Damage", "ShipWrecked", -1, target.Id.Value, cause);
        }
    }

    public static int LiveCells(ShipState ship, Sector sector) =>
        ship.Components.Where(m => m.Sector == sector).Sum(m => m.CellsAlive);
}
