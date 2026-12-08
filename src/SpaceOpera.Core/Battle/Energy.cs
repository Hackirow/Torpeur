namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 2 : énergie. Production = somme des réacteurs × rendement. La demande est servie par ordre de priorité :
/// propulsion, armes du flanc engagé, déflecteurs, senseurs, brouilleurs, conduite de tir, baies, PC avaries,
/// puis le reste. Un module non servi est coupé pour le round (EnergyShortfall).
/// </summary>
public static class Energy
{
    /// <summary>Rang de priorité d'un module ; plus petit = servi d'abord.</summary>
    public static int Priority(ModuleState module, Sector engagedFlank)
    {
        foreach (var effect in module.Def.Effects)
            switch (effect)
            {
                case Thrust: return 0;
                case WeaponMount when module.Mount != Mount.Flank || module.Sector == engagedFlank: return 1;
                case WeaponMount: return int.MaxValue; // flanc non engagé : pas servi
                case Shield: return 2;
                case Sensor: return 3;
                case Jammer: return 4;
                case FireControl: return 5;
                case Bay: return 6;
                case DamageControl: return 7;
            }
        return 8;
    }

    public static void Apply(BattleState state, IReadOnlyList<ShipState> ships, IReadOnlyDictionary<ShipId, SetThrust> orders, BattleJournal journal)
    {
        foreach (var ship in ships)
        {
            if (ship.Modules.Length == 0) continue;
            int produced = ship.Modules.Sum(m => m.Def.EffectsOf<EnergyProduction>().Sum(e => e.Amount) * m.EfficiencyPercent / 100);
            bool thrusting = orders.TryGetValue(ship.Id, out var order) && order.Throttle > 0;
            int available = produced, spent = 0;

            foreach (var module in ship.Modules) module.Powered = false;
            var demanding = ship.Modules
                .Select((m, index) => (m, index))
                .Where(x => x.m.Alive && x.m.Def.EnergyDemand > 0)
                .Where(x => thrusting || !x.m.Def.EffectsOf<Thrust>().Any())
                .Select(x => (x.m, x.index, rank: Priority(x.m, ship.EngagedFlank)))
                .Where(x => x.rank != int.MaxValue)
                .OrderBy(x => x.rank).ThenBy(x => x.index);

            foreach (var (module, index, _) in demanding)
            {
                int demand = module.Def.EnergyDemand;
                if (demand <= available)
                {
                    module.Powered = true;
                    available -= demand;
                    // Une arme ne consomme que si elle tire (phase 5) : sa part est seulement réservée ici.
                    if (!module.Def.EffectsOf<WeaponMount>().Any()) spent += demand;
                }
                else
                {
                    journal.Add(state.Round, "Energy", "EnergyShortfall", ship.Id.Value, -1, null, index, demand, available);
                }
            }
            // Modules sans demande (réacteur, soutes, coque) : toujours actifs s'ils sont vivants.
            foreach (var module in ship.Modules)
                if (module.Alive && module.Def.EnergyDemand == 0) module.Powered = true;

            ship.EnergyProduced = produced;
            ship.EnergySpent = spent;
            ship.Thrust = ship.Modules.Where(m => m.Powered)
                .Sum(m => (double)m.Def.EffectsOf<Thrust>().Sum(t => t.Amount) * m.EfficiencyPercent / 100);
            journal.Add(state.Round, "Energy", "EnergyBalance", ship.Id.Value, -1, null, produced, spent, available);
        }
    }
}
