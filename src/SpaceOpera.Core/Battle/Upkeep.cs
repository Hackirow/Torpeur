namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 9 : entretien. Régénération des boucliers servis en énergie, délais des lanceurs, réarmement en baie,
/// PC avaries (une case hors cœur tous les N rounds). Pertes des escadres et rupture (risque accepté de la doctrine).
/// </summary>
public static class Upkeep
{
    public static void Apply(BattleState state, BattleJournal journal)
    {
        foreach (var ship in state.Ships.Where(s => s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value))
        {
            foreach (var flank in ShipState.ShieldSides)
            {
                int regen = ship.Modules.Where(m => m.Sector == flank && m.Powered && m.Functional)
                    .Sum(m => m.Def.EffectsOf<Shield>().Sum(s => s.Regen)) * Infiltration.ShieldRegenPercent(ship.Emission) / 100;
                if (regen > 0) ship.SetShield(flank, Math.Min(ship.ShieldCapacity(flank), ship.ShieldOf(flank) + regen));
            }

            foreach (var module in ship.Modules)
                if (module.Cooldown > 0) module.Cooldown--;

            // Charge des rayons servis (n° 927) : + Transformation × rendement, plafonnée à l'Accumulation ;
            // l'énergie de charge compte dans la dépense du round, donc dans la signature.
            foreach (var ray in ship.Modules.Where(m => m.Powered && m.Functional && m.Weapon is { IsCharged: true }))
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

            foreach (var dc in ship.Modules.Where(m => m.Powered && m.Functional))
                foreach (var effect in dc.Def.EffectsOf<DamageControl>())
                    if (effect.RoundsPerRepair > 0 && state.Round % effect.RoundsPerRepair == 0)
                        Repair(state, ship, journal);
        }
        Squadrons.UpdateLosses(state, journal);
    }

    /// <summary>Remet une case au premier module endommagé hors cœur, dans l'ordre des modules.</summary>
    private static void Repair(BattleState state, ShipState ship, BattleJournal journal)
    {
        for (int i = 0; i < ship.Modules.Length; i++)
        {
            var m = ship.Modules[i];
            // Un module détruit revient au chantier (n° 1054) : le PC avaries ne le reprend pas.
            if (m.Sector == Sector.Core || m.Destroyed || m.CellsAlive >= m.Def.Volume) continue;
            m.CellsAlive++;
            ship.DestroyedCells[m.Sector] = Math.Max(0, ship.DestroyedCells.GetValueOrDefault(m.Sector) - 1);
            journal.Add(state.Round, "Upkeep", "CellRepaired", ship.Id.Value, -1, null, (int)m.Sector, i);
            return;
        }
    }
}
