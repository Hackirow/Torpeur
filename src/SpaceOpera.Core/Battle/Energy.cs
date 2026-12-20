namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 2 : énergie. Production = somme des réacteurs × rendement. La demande est servie par ordre de priorité :
/// propulsion, armes du flanc engagé, déflecteurs, senseurs, brouilleurs, conduite de tir, baies, PC avaries,
/// puis le reste. Un module non servi est coupé pour l'impulse (EnergyShortfall).
/// Le générateur brûle du condensat au prorata de la puissance produite (échelle CODE + TEST, rapport n° 11).
/// À sec, il ne produit plus rien : tout module qui demande de l'énergie est inopérant (n° 1232, GeneratorDry) ;
/// le vaisseau garde sa vitesse (n° 787) et ses armes sans demande d'énergie.
/// </summary>
public static class Energy
{
    /// <summary>Puissance d'un emplacement de générateur (n° 788), en base 100 (n° 1436).</summary>
    public const int PowerPerSlot = 120;

    /// <summary>Condensat brûlé par emplacement de générateur et par step à pleine puissance (rapport TEST n° 11).</summary>
    public const int FuelPerSlotStep = 5;

    /// <summary>Dette de combustion qui vaut 1 condensat : la dette croît de puissance × <see cref="FuelPerSlotStep"/> par impulse.</summary>
    public const int BurnPerFuel = PowerPerSlot * UniversalClock.ImpulsesPerStep;

    /// <summary>Condensat disponible dans les réservoirs en service.</summary>
    public static int FuelOf(ShipState ship) =>
        ship.Components.Where(m => m.Functional && m.Def.EffectsOf<Storage>().Any(s => s.Kind == StockKind.Fuel)).Sum(m => m.Stock);

    /// <summary>Rang de priorité d'un module ; plus petit = servi d'abord.</summary>
    public static int Priority(ComponentState module, Sector engagedFlank) =>
        Priority(module, engagedFlank, Doctrine.DefaultEnergyPriority);

    /// <summary>Rang selon l'ordre de la doctrine ; un usage absent de l'ordre passe après tous les autres.</summary>
    public static int Priority(ComponentState module, Sector engagedFlank, IReadOnlyList<EnergyUse> order) =>
        Priority(module, engagedFlank, order, allSides: false);

    /// <summary><paramref name="allSides"/> : une station n'a pas de flanc engagé et sert les armes de tous ses flancs (Retenu CODE).</summary>
    public static int Priority(ComponentState module, Sector engagedFlank, IReadOnlyList<EnergyUse> order, bool allSides)
    {
        int Rank(EnergyUse use)
        {
            for (int i = 0; i < order.Count; i++) if (order[i] == use) return i;
            return order.Count;
        }
        foreach (var effect in module.Def.Effects)
            switch (effect)
            {
                case Thrust or StationDrive: return Rank(EnergyUse.Thrust);
                case WeaponMount when allSides || module.Mount != Mount.Flank || module.Sector == engagedFlank: return Rank(EnergyUse.Weapons);
                case WeaponMount: return int.MaxValue; // flanc non engagé : pas servi
                case Shield: return Rank(EnergyUse.Shields);
                case Sensor: return Rank(EnergyUse.Sensors);
                case Jammer: return Rank(EnergyUse.Jammers);
                case Bay or FlightControl: return Rank(EnergyUse.Bays);
                case DamageControl or Workshop: return Rank(EnergyUse.DamageControl);
            }
        return order.Count + 1;
    }

    public static void Apply(BattleState state, IReadOnlyList<ShipState> ships, IReadOnlyDictionary<ShipId, SetThrust> orders, BattleJournal journal)
    {
        foreach (var ship in ships)
        {
            if (ship.Components.Length == 0) continue;
            int produced = ship.Components.Sum(m => m.Def.EffectsOf<EnergyProduction>().Sum(e => e.Amount) * m.EfficiencyPercent / 100)
                * Infiltration.GeneratorPercent(ship.Emission) / 100;
            if (produced > 0)
            {
                if (FuelOf(ship) == 0)
                {
                    // Cause : réservoirs vides, détruits ou hors service. Signalé une fois, à l'impulse où le générateur s'arrête.
                    if (!ship.GeneratorDry) journal.Add(state.Impulse, "Energy", "GeneratorDry", ship.Id.Value, -1, null, produced);
                    ship.GeneratorDry = true;
                    produced = 0;
                }
                else
                {
                    ship.GeneratorDry = false;
                    ship.FuelBurn += produced * FuelPerSlotStep;
                    int due = Math.Min(ship.FuelBurn / BurnPerFuel, FuelOf(ship));
                    Fire.TakeStock(ship, StockKind.Fuel, due);
                    ship.FuelBurn -= due * BurnPerFuel;
                }
            }
            bool silent = ship.Emission == Emission.Silent;
            bool thrusting = !silent && orders.TryGetValue(ship.Id, out var order) && order.Throttle > 0;
            int available = produced, spent = 0;

            foreach (var module in ship.Components) module.Powered = false;
            var demanding = ship.Components
                .Select((m, index) => (m, index))
                .Where(x => x.m.Functional && x.m.Def.EnergyDemand > 0)
                .Where(x => thrusting || !x.m.Def.EffectsOf<Thrust>().Any())
                .Where(x => !silent || !x.m.Def.EffectsOf<Shield>().Any())
                // Moteur de station (n° 756) : il ne consomme que pendant un sixième de tour.
                .Where(x => StationRotation.IsRotating(ship) || !x.m.Def.EffectsOf<StationDrive>().Any())
                .Select(x => (x.m, x.index, rank: silent || ship.Emission == Emission.Reduced
                    ? Infiltration.Priority(x.m, Priority(x.m, ship.EngagedFlank, ship.EnergyPriority, ship.Design.IsStation))
                    : Priority(x.m, ship.EngagedFlank, ship.EnergyPriority, ship.Design.IsStation)))
                .Where(x => x.rank != int.MaxValue)
                .OrderBy(x => x.rank).ThenBy(x => x.index);

            foreach (var (module, index, _) in demanding)
            {
                // Propulseurs dégradés (n° 752) : la poussée et la consommation baissent ensemble.
                int demand = module.Def.EffectsOf<Thrust>().Any()
                    ? module.Def.EnergyDemand * Infiltration.ThrustPercent(ship.Emission) / 100
                    : module.Def.EnergyDemand;
                if (demand <= available)
                {
                    module.Powered = true;
                    available -= demand;
                    // Une arme ne consomme que si elle tire (phase 5) : sa part est seulement réservée ici.
                    if (!module.Def.EffectsOf<WeaponMount>().Any()) spent += demand;
                }
                else
                {
                    journal.Add(state.Impulse, "Energy", "EnergyShortfall", ship.Id.Value, -1, null, index, demand, available);
                }
            }
            // Modules sans demande (réacteur, soutes, coque) : toujours actifs s'ils sont vivants.
            foreach (var module in ship.Components)
                if (module.Functional && module.Def.EnergyDemand == 0) module.Powered = true;

            ship.EnergyProduced = produced;
            ship.EnergySpent = spent;
            ship.Thrust = ship.Components.Where(m => m.Powered)
                .Sum(m => (double)m.Def.EffectsOf<Thrust>().Sum(t => t.Amount) * m.EfficiencyPercent / 100)
                * Infiltration.ThrustPercent(ship.Emission) / 100;
            journal.Add(state.Impulse, "Energy", "EnergyBalance", ship.Id.Value, -1, null, produced, spent, available);
        }
    }
}
