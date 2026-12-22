namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 9 : entretien. Régénération des boucliers servis en énergie, délais des lanceurs, réarmement en baie,
/// PC avaries (une case hors cœur tous les N impulses). Pertes des escadres et rupture (risque accepté de la doctrine).
/// </summary>
public static class Upkeep
{
    public static void Apply(BattleState state, BattleJournal journal)
    {
        foreach (var ship in state.Ships.Where(s => s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value))
        {
            foreach (var flank in ShipState.ShieldSides)
            {
                int regen = ship.Components.Where(m => m.Sector == flank && m.Powered && m.Functional)
                    .Sum(m => m.Def.EffectsOf<Shield>().Sum(s => s.Regen)) * Infiltration.ShieldRegenPercent(ship.Emission) / 100;
                if (regen > 0) ship.SetShield(flank, Math.Min(ship.ShieldCapacity(flank), ship.ShieldOf(flank) + regen));
            }

            foreach (var module in ship.Components)
                if (module.Cooldown > 0) module.Cooldown--;

            // Charge des rayons servis (n° 927) : + Transformation × rendement, plafonnée à l'Accumulation ;
            // l'énergie de charge compte dans la dépense de l'impulse, donc dans la signature.
            foreach (var ray in ship.Components.Where(m => m.Powered && m.Functional && m.Weapon is { IsCharged: true }))
            {
                var charge = ray.Weapon!.Charge!;
                if (ray.Charge >= charge.Accumulation) continue;
                ray.Charge = Math.Min(charge.Accumulation, ray.Charge + charge.Transformation * ray.EfficiencyPercent / 100);
                ship.EnergySpent += ray.Def.EnergyDemand;
            }

            foreach (var entry in ship.Hangar)
            {
                for (int i = 0; i < entry.Rearming.Count; i++) entry.Rearming[i]--;
                int ready = entry.Rearming.RemoveAll(r => r <= 0);
                entry.Ready += ready;
            }

            foreach (var dc in ship.Components.Where(m => m.Powered && m.Functional))
                foreach (var effect in dc.Def.EffectsOf<DamageControl>())
                    if (effect.ImpulsesPerRepair > 0 && state.Impulse % CrewExperience.RepairInterval(effect.ImpulsesPerRepair, ship.Experience) == 0)
                        Repair(state, ship, journal);

            for (int w = 0; w < ship.Components.Length; w++)
            {
                var workshop = ship.Components[w];
                if (!workshop.Powered || !workshop.Functional) continue;
                foreach (var effect in workshop.Def.EffectsOf<Workshop>())
                    RunWorkshop(state, ship, workshop, w, effect, journal);
            }
        }
        Squadrons.UpdateLosses(state, journal);
    }

    /// <summary>
    /// Atelier revu (n° 1040, 1041) : la cadence, au rendement du module, s'accumule en centièmes de case ; chaque case
    /// refaite coûte la consommation en kits, prélevée dans les magasins (centièmes reportés). Priorité : ordre des
    /// modules du plan, cœur compris (Retenu CODE, en attendant la liste de la doctrine, n° 1036). Réparation légère :
    /// cases d'un module qui en garde une ; lourde : aussi un module dont toutes les cases sont touchées, sauf s'il a
    /// explosé (Retenu CODE, soumis à JB). Sans kits, l'atelier s'arrête et le journal le dit. La cadence suit le
    /// rang de l'équipage (n° 1702), comme l'intervalle du PC avaries.
    /// </summary>
    private static void RunWorkshop(BattleState state, ShipState ship, ComponentState workshop, int index, Workshop effect, BattleJournal journal)
    {
        workshop.RepairCarry += effect.CellsPercent * workshop.EfficiencyPercent / 100 * CrewExperience.SpeedPercent(ship.Experience) / 100;
        while (workshop.RepairCarry >= 100)
        {
            int target = Array.FindIndex(ship.Components, m => !m.Exploded && m.CellsAlive < m.Def.Volume && (m.CellsAlive > 0 || effect.Heavy));
            if (target < 0) { workshop.RepairCarry = 0; return; }
            int debt = workshop.KitsCarry + effect.KitsPercent;
            if (!Fire.TakeStock(ship, StockKind.Kits, debt / 100))
            {
                workshop.RepairCarry = 100; // en attente de kits, sans accumuler
                journal.Add(state.Impulse, "Upkeep", "RepairStalled", ship.Id.Value, -1, null, index, debt / 100);
                return;
            }
            workshop.KitsCarry = debt % 100;
            workshop.RepairCarry -= 100;
            var m = ship.Components[target];
            bool restored = m.CellsAlive == 0;
            m.CellsAlive++;
            ship.DestroyedCells[m.Sector] = Math.Max(0, ship.DestroyedCells.GetValueOrDefault(m.Sector) - 1);
            var e = journal.Add(state.Impulse, "Upkeep", "CellRepaired", ship.Id.Value, -1, null, (int)m.Sector, target, index);
            if (restored) journal.Add(state.Impulse, "Upkeep", "ComponentRestored", ship.Id.Value, -1, e, (int)m.Sector, target);
        }
    }

    /// <summary>Remet une case au premier module endommagé hors cœur, dans l'ordre des modules.</summary>
    private static void Repair(BattleState state, ShipState ship, BattleJournal journal)
    {
        for (int i = 0; i < ship.Components.Length; i++)
        {
            var m = ship.Components[i];
            // Un module détruit revient au chantier (n° 1054) : le PC avaries ne le reprend pas.
            if (m.Sector == Sector.Core || m.Destroyed || m.CellsAlive >= m.Def.Volume) continue;
            m.CellsAlive++;
            ship.DestroyedCells[m.Sector] = Math.Max(0, ship.DestroyedCells.GetValueOrDefault(m.Sector) - 1);
            journal.Add(state.Impulse, "Upkeep", "CellRepaired", ship.Id.Value, -1, null, (int)m.Sector, i);
            return;
        }
    }
}
