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
                int regen = ship.Modules.Where(m => m.Sector == flank && m.Powered && m.Alive)
                    .Sum(m => m.Def.EffectsOf<Shield>().Sum(s => s.Regen)) * Infiltration.ShieldRegenPercent(ship.Emission) / 100;
                if (regen > 0) ship.SetShield(flank, Math.Min(ship.ShieldCapacity(flank), ship.ShieldOf(flank) + regen));
            }

            foreach (var module in ship.Modules)
                if (module.Cooldown > 0) module.Cooldown--;

            foreach (var entry in ship.Hangar)
            {
                for (int i = 0; i < entry.Rearming.Count; i++) entry.Rearming[i]--;
                int ready = entry.Rearming.RemoveAll(r => r <= 0);
                entry.Ready += ready;
            }

            foreach (var dc in ship.Modules.Where(m => m.Powered && m.Alive))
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
            if (m.Sector == Sector.Core || m.CellsAlive >= m.Def.Volume) continue;
            m.CellsAlive++;
            ship.DestroyedCells[m.Sector] = Math.Max(0, ship.DestroyedCells.GetValueOrDefault(m.Sector) - 1);
            journal.Add(state.Round, "Upkeep", "CellRepaired", ship.Id.Value, -1, null, (int)m.Sector, i);
            return;
        }
    }
}
