namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 6 : lancements. Un lanceur prêt tire une salve d'un missile vers une piste dans son arc et à portée ;
/// une conduite de tir guide une salve en vol. Chaque impulse, sortent les places permises par le plus petit de deux
/// plafonds : le débit des baies servies et les opérations des Tours servies (n° 994) ; sans Tour, rien ne sort.
/// Chaque sortie consomme carburant et munitions par place, pris dans les soutes du porteur (n° 125).
/// </summary>
public static class Launch
{
    /// <summary>Débit des baies servies, en places par impulse (n° 993).</summary>
    public static int BayThroughput(ShipState ship) =>
        ship.Components.Where(m => m.Powered && m.Functional).Sum(m => m.Def.EffectsOf<Bay>().Sum(b => b.Throughput));

    /// <summary>Opérations des Tours servies, en parasites par impulse (n° 994, 1009).</summary>
    public static int TowerOperations(ShipState ship) =>
        ship.Components.Where(m => m.Powered && m.Functional).Sum(m => m.Def.EffectsOf<FlightControl>().Sum(t => t.Operations));

    /// <summary>
    /// Plafond de sortie de l'impulse (n° 994), en parasites de <paramref name="placesEach"/> places : le plus petit du débit des
    /// baies (en places) et des opérations des Tours (en parasites).
    /// </summary>
    public static int SortieCeiling(ShipState ship, int placesEach = 1) =>
        placesEach <= 0 ? 0 : Math.Min(BayThroughput(ship) / placesEach, TowerOperations(ship));

    public static void Apply(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        var byId = ships.ToDictionary(s => s.Id.Value);
        foreach (var ship in ships)
        {
            LaunchMissiles(state, ship, byId, journal);
            LaunchParasites(state, ship, byId, journal);
        }
    }

    public static int GuidanceCapacity(ShipState ship) =>
        ship.Components.Where(m => m.Powered && m.Functional).Sum(m => m.Def.EffectsOf<WeaponMount>().Sum(w => w.Links));

    private static void LaunchMissiles(BattleState state, ShipState ship, Dictionary<int, ShipState> byId, BattleJournal journal)
    {
        var table = state.ContactsOf(ship.Side);
        for (int index = 0; index < ship.Components.Length; index++)
        {
            var launcher = ship.Components[index];
            if (launcher.Weapon is not { Family: WeaponFamily.Launcher, MissileId: not null } w || launcher.Missile is not { } missile) continue;
            if (!launcher.Powered || !launcher.Functional || launcher.Cooldown > 0) continue;
            var target = Fire.ChooseTarget(state, ship, launcher, table, byId);
            if (target is null) continue;
            // Un lanceur ne consomme que l'ordonnance (n° 723).
            if (!Fire.TakeStock(ship, StockKind.Ordnance, missile.Ordnance))
            {
                journal.Add(state.Impulse, "Launch", "OutOfOrdnance", ship.Id.Value, target.Value.Ship.Id.Value, null, index);
                continue;
            }

            var targetShip = target.Value.Ship;
            bool guided = state.Swarms.Count(s => s.GuidedBy == ship.Id) < GuidanceCapacity(ship);
            var swarm = new SwarmState
            {
                Id = new SwarmId(state.NextSwarmId++), Side = ship.Side, Missile = missile,
                Count = 1, LeadHitPoints = missile.HitPoints, Hex = ship.Hex, CameFrom = ship.Hex,
                ImpulsesLeft = missile.EnduranceImpulses, Target = targetShip.Id, Carrier = ship.Id,
                GuidedBy = guided ? ship.Id : null,
            };
            // Route de départ : droit vers la cible ; une salve non guidée la garde ensuite.
            swarm.Speed = ship.Hex.StepToward(targetShip.Hex, swarm.Pace) - ship.Hex;
            state.Swarms.Add(swarm);
            launcher.Cooldown = w.ImpulsesBetweenSalvos;
            ship.EnergySpent += launcher.Def.EnergyDemand;
            ship.FireNoise += Detection.FireNoise(w.Family);
            var launched = journal.Add(state.Impulse, "Launch", "MissileLaunched", ship.Id.Value, targetShip.Id.Value, null, swarm.Id.Value, guided ? 1 : 0);
            state.Relations.FireReceived(state.Impulse, ship.Side, targetShip.Side, launched, journal);
        }
    }

    private static void LaunchParasites(BattleState state, ShipState ship, Dictionary<int, ShipState> byId, BattleJournal journal)
    {
        ship.LaunchingPlaces = 0;
        if (ship.LaunchOrders.Count == 0) return;
        int places = BayThroughput(ship), operations = TowerOperations(ship);
        // Porteur sous le feu (n° 1703) : un ennemi de la table de contacts l'a dans l'arc et à portée d'une arme directe ;
        // les baies et les Tours tournent à mi-cadence, arrondie au-dessus (Retenu CODE).
        if (ThreatOf(state, ship, byId) is { } threat)
        {
            places = (places + 1) / 2;
            operations = (operations + 1) / 2;
            journal.Add(state.Impulse, "Launch", "LaunchUnderFire", ship.Id.Value, threat.Id.Value, null, places, operations);
        }
        foreach (var order in ship.LaunchOrders)
        {
            var entry = ship.Hangar.FirstOrDefault(h => h.Def.Id == order.ParasiteId);
            if (entry is null) { journal.Add(state.Impulse, "Launch", "CommandRejected", ship.Id.Value, -1, null); continue; }
            var def = entry.Def;
            if (!ParasiteMissions.For(def.Role).Contains(order.Mission))
            {
                journal.Add(state.Impulse, "Launch", "CommandRejected", ship.Id.Value, -1, null);
                continue;
            }
            ShipId? target = order.Mission == ParasiteMission.Strike && order.TrackId is { } track
                             && state.ContactsOf(ship.Side).Find(track) is { } c && !c.IsGhost(state.Impulse)
                             && byId.TryGetValue(track, out var prey) && state.Relations.MayFire(ship.Side, prey.Side) ? new ShipId(track) : null;
            // Une frappe sans piste valide n'a pas de cible : elle ne part pas.
            if (order.Mission == ParasiteMission.Strike && target is null)
            {
                journal.Add(state.Impulse, "Launch", "LaunchBlocked", ship.Id.Value, -1, null);
                continue;
            }
            int count = Math.Min(order.Count, Math.Min(entry.Ready, def.BaySlots == 0 ? 0 : Math.Min(places / def.BaySlots, operations)));
            // Réarmement d'une sortie (n° 723, Retenu CODE) : ordonnance pour un parasite armé de torpilles ou de missiles,
            // munitions pour un parasite armé de canons.
            var sortieStock = entry.Weapons.Any(w => w.Family is WeaponFamily.Launcher or WeaponFamily.Torpedo) ? StockKind.Ordnance : StockKind.Ammo;
            while (count > 0 && !(HasStock(ship, StockKind.Fuel, def.FuelPerSortie * def.BaySlots * count)
                                  && HasStock(ship, sortieStock, def.AmmoPerSortie * def.BaySlots * count)))
                count--;
            if (count == 0) { journal.Add(state.Impulse, "Launch", "LaunchBlocked", ship.Id.Value, -1, null); continue; }

            Fire.TakeStock(ship, StockKind.Fuel, def.FuelPerSortie * def.BaySlots * count);
            Fire.TakeStock(ship, sortieStock, def.AmmoPerSortie * def.BaySlots * count);
            entry.Ready -= count;
            places -= count * def.BaySlots;
            ship.LaunchingPlaces += count * def.BaySlots;
            operations -= count;

            var swarm = new SwarmState
            {
                Id = new SwarmId(state.NextSwarmId++), Side = ship.Side, Parasite = def, Weapons = entry.Weapons,
                Count = count, LeadHitPoints = def.HitPoints, Hex = ship.Hex, CameFrom = ship.Hex,
                ImpulsesLeft = def.EnduranceImpulses, Target = target, Carrier = ship.Id, ShotsLeft = def.ShotsPerSortie,
                Mission = order.Mission, TrackId = order.Mission == ParasiteMission.Strike ? null : order.TrackId, Area = order.Area is { } area ? Hex.FromPlane(area) : null,
                Echelon = (state.SquadronOf(ship)?.ParasiteEchelons ?? ParasiteEchelons.Default).Of(count),
            };
            state.Swarms.Add(swarm);
            journal.Add(state.Impulse, "Launch", "ParasitesLaunched", ship.Id.Value, target?.Value ?? order.TrackId ?? -1, null,
                swarm.Id.Value, count, (int)order.Mission);
        }
    }

    /// <summary>Premier ennemi connu (piste non fantôme) qui tient le porteur à portée et dans l'arc d'une arme directe en état.</summary>
    internal static ShipState? ThreatOf(BattleState state, ShipState carrier, Dictionary<int, ShipState> byId)
    {
        foreach (var contact in state.ContactsOf(carrier.Side).Tracks.OrderBy(c => c.TrackId))
        {
            if (contact.IsGhost(state.Impulse) || contact.Level == ContactLevel.None) continue;
            if (!byId.TryGetValue(contact.TrackId, out var enemy) || !state.Relations.MayFire(enemy.Side, carrier.Side)) continue;
            int distance = enemy.Hex.DistanceTo(carrier.Hex);
            if (enemy.Components.Any(m => m.Weapon is { IsDirect: true } w && m.Functional && distance <= w.Range
                                          && Fire.InArc(enemy, m, carrier.Hex)))
                return enemy;
        }
        return null;
    }

    private static bool HasStock(ShipState ship, StockKind kind, int amount) =>
        amount <= 0 || ship.Components.Where(m => m.Functional && m.Def.EffectsOf<Storage>().Any(s => s.Kind == kind)).Sum(m => m.Stock) >= amount;
}
