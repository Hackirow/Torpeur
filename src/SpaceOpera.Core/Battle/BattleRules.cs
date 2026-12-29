namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

/// <summary>
/// Issue d'une bataille. <see cref="Winner"/> garde la lecture à deux camps ; <see cref="Sides"/> donne l'issue jugée
/// par chaque camp (n° 1832).
/// </summary>
public sealed record BattleOutcome(SideId? Winner, string Reason)
{
    public IReadOnlyList<SideResult> Sides { get; init; } = [];
    public SideResult? Of(SideId side) => Sides.FirstOrDefault(r => r.Side == side);

    /// <summary>Égalité par valeur, issues des camps comprises (rejeu déterministe).</summary>
    public bool Equals(BattleOutcome? other) =>
        other is not null && Winner == other.Winner && Reason == other.Reason && Sides.SequenceEqual(other.Sides);

    public override int GetHashCode() => HashCode.Combine(Winner, Reason, Sides.Count);
}

/// <summary>Plan tactique de l'issue d'un camp (n° 1832) : mineure si ses pertes infligées valent au moins 1,25 fois ses pertes subies, majeure au double.</summary>
public enum TacticalResult { None, Minor, Major }

/// <summary>Rôle d'un camp dans l'engagement (n° 1828) : sans défenseur désigné, aucun.</summary>
public enum BattleRole { None, Defender, Attacker }

/// <summary>
/// Issue d'un camp, de son point de vue (n° 1832) : valeur des pertes infligées et subies, plan tactique. Le plan
/// stratégique (objectif de la mission atteint en partie ou en entier) se juge hors du moteur naval, par la scène qui
/// connaît la mission ; les pertes par paire (<see cref="BattleState.Losses"/>) nourrissent les fronts (n° 1738).
/// </summary>
public sealed record SideResult(SideId Side, BattleRole Role, int Inflicted, int Suffered, TacticalResult Tactical)
{
    public static TacticalResult Judge(int inflicted, int suffered) =>
        inflicted > 0 && inflicted >= 2 * suffered ? TacticalResult.Major
        : inflicted > 0 && 4 * inflicted >= 5 * suffered ? TacticalResult.Minor
        : TacticalResult.None;
}

/// <summary>
/// Déroulement d'un impulse en dix phases, dans un ordre fixe (onglet Spécification tranche 1).
/// Les dix phases sont en place : commandes, énergie, mouvement newtonien (n° 45), détection (n° 297, 370),
/// tirs directs (n° 902, 291), lancements, vecteurs, dégâts (n° 292), entretien et fin (n° 71, 122).
/// À l'intérieur d'une phase, les vaisseaux sont traités par identifiant croissant.
/// </summary>
public sealed class BattleRules
{
    /// <summary>La poussée s'accumule en centièmes d'hexagone par impulse avant de changer la vitesse (Retenu CODE).</summary>
    public const int ThrustCreditPerHex = 100;

    public BattleOutcome? Step(BattleState state, IReadOnlyList<ICommand> commands, BattleJournal journal)
    {
        if (state.Impulse == 0)
        {
            CrewExperience.Announce(state, journal);                  // rang des équipages non Rodés (n° 1702)
            Navigation.Emerge(state, journal);                        // « Émerger » avant le premier impulse (n° 651)
        }
        state.Impulse++;
        var ships = state.Ships.Where(s => s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value).ToList();
        // Plans (n° 729) : affectations de l'impulse, puis avancement ; les ordres des étapes passent avant les autres.
        foreach (var assign in commands.OfType<AssignPlan>()) Plans.PlanRunner.Assign(state, assign, journal);
        commands = [.. Plans.PlanRunner.Advance(state, journal), .. commands.Where(c => c is not AssignPlan)];
        var orders = ApplyCommands(state, ships, commands, journal);  // 1. Commandes
        Energy.Apply(state, ships, orders, journal);                  // 2. Énergie
        Move(state, ships, orders, journal);                          // 3. Mouvement
        StationRotation.Advance(state, ships, journal);               //    et rotation des stations (n° 758)
        Detection.Apply(state, ships, journal);                       // 4. Détection
        var hits = Fire.Apply(state, ships, journal);                  // 5. Tirs directs
        Launch.Apply(state, ships, journal);                          // 6. Lancements
        hits.AddRange(Vectors.Apply(state, journal));                 // 7. Vecteurs
        Damage.Apply(state, hits, journal);                           // 8. Dégâts (coups simultanés)
        Upkeep.Apply(state, journal);                                 // 9. Entretien
        return CheckEnd(state, journal);                              // 10. Fin
    }

    private static Dictionary<ShipId, SetThrust> ApplyCommands(
        BattleState state, List<ShipState> ships, IReadOnlyList<ICommand> commands, BattleJournal journal)
    {
        var orders = new Dictionary<ShipId, SetThrust>();
        foreach (var ship in ships) ship.LaunchOrders.Clear();
        var byId = ships.ToDictionary(s => s.Id);

        // Couches mission et escadre d'abord : les ordres retardés a l'impulse précédent passent sans nouveau jet,
        // puis les nouveaux ordres ; enfin la doctrine de l'escadre descend sur ses vaisseaux.
        foreach (var sq in state.Squadrons.OrderBy(q => q.Id.Value))
        {
            var delayed = sq.Delayed.ToList();
            sq.Delayed.Clear();
            foreach (var command in delayed) ApplySquadronCommand(state, command, journal, rolled: true);
        }
        foreach (var command in commands.OfType<ISquadronCommand>())
            ApplySquadronCommand(state, command, journal, rolled: false);
        Squadrons.PushDoctrine(state, ships);

        foreach (var command in commands)
        {
            if (command is ISquadronCommand) continue;
            if (command.Ship is not { } id || !byId.TryGetValue(id, out var ship))
            {
                journal.Add(state.Impulse, "Commands", "CommandRejected", command.Ship?.Value ?? -1, -1, null);
                continue;
            }
            switch (command)
            {
                case SetThrust when ship.Design.IsStation:
                    // Une station ne se déplace pas ; elle ne tourne que par son moteur (n° 756, 758).
                    journal.Add(state.Impulse, "Commands", "CommandRejected", id.Value, -1, null);
                    break;
                case SetThrust t:
                    orders[id] = t with { Throttle = Math.Clamp(t.Throttle, 0.0, 1.0) };
                    break;
                case RotateStation r:
                    if (!StationRotation.Start(state, ship, r.Quarters, journal))
                        journal.Add(state.Impulse, "Commands", "CommandRejected", id.Value, -1, null);
                    break;
                case LaunchParasites l when l.Count > 0:
                    ship.LaunchOrders.Add(l);
                    break;
                case RecallParasites recall:
                    // Rappel (n° 1650) : chaque essaim du porteur encore en mission rentre ; journalisé avec sa cause.
                    foreach (var swarm in state.Swarms.Where(w => w.Carrier == ship.Id && w.Count > 0 && !w.Returning
                        && (!recall.AttacksOnly || !w.IsMissile && RecallParasites.IsAttack(w.Mission))))
                    {
                        swarm.Returning = true;
                        journal.Add(state.Impulse, "Commands", "ParasitesRecalled", swarm.Side.Value, swarm.Id.Value, null, swarm.Count, ship.Id.Value);
                    }
                    break;
                case FireAt f:
                    ship.TargetTrack = f.TrackId;
                    break;
                case EngageFlank e when e.Flank is Definitions.Sector.Port or Definitions.Sector.Starboard:
                    ship.EngagedFlank = e.Flank;
                    break;
                default:
                    journal.Add(state.Impulse, "Commands", "CommandRejected", id.Value, -1, null);
                    break;
            }
        }
        return orders;
    }

    private static void ApplySquadronCommand(BattleState state, ISquadronCommand command, BattleJournal journal, bool rolled)
    {
        var sq = state.Squadrons.FirstOrDefault(s => s.Id == command.Squadron);
        bool ok = sq is not null;
        // Jet de commandement (n° 645) : changement d'ordre (mission, posture, manœuvre) ou engagement.
        // Un simple changement de piste n'est pas un nouvel ordre (Retenu CODE).
        if (sq is not null && !rolled && NeedsRoll(state, sq, command, out bool engagement))
        {
            var outcome = SquadronCommand.Roll(state, sq, engagement ? "engagement" : "order", engagement, state.Impulse, journal);
            if (engagement) sq.Engaged = true;
            if (outcome == Moves.MoveOutcome.Failure)
            {
                sq.Delayed.Add(command);
                journal.Add(state.Impulse, "Commands", "OrderDelayed", sq.Id.Value, sq.Side.Value, null);
                return;
            }
        }
        if (sq is not null)
            switch (command)
            {
                case SetMission m:
                    sq.Mission = m.Mission;
                    sq.Waypoints = [.. m.Waypoints];
                    break;
                case SetPosture p:
                    sq.Posture = p.Posture;
                    break;
                case SetEmission e:
                    if (e.Emission != sq.Emission)
                        journal.Add(state.Impulse, "Commands", "EmissionSet", sq.Id.Value, sq.Side.Value, null, (int)sq.Emission, (int)e.Emission);
                    sq.Emission = e.Emission;
                    break;
                case DetachShip d when state.Ships.FirstOrDefault(x => x.Id == d.Detached && x.Squadron == sq.Id && x.Side == sq.Side) is { } detached:
                    if (!detached.Detached)
                        journal.Add(state.Impulse, "Commands", "ShipDetached", detached.Id.Value, sq.Id.Value, null);
                    detached.Detached = true;
                    break;
                // Une escadre rompue garde Disengage (n° 122) mais peut encore choisir sa cible.
                case SetManeuver m:
                    if (!sq.Broken) sq.Maneuver = m.Maneuver;
                    sq.TargetTrack = m.TrackId;
                    break;
                case SetEngagementRange r when r.Range >= 0:
                    if (r.Range != sq.EngagementRange)
                        journal.Add(state.Impulse, "Commands", "EngagementRangeSet", sq.Id.Value, sq.Side.Value, null, sq.EngagementRange, r.Range);
                    sq.EngagementRange = r.Range;
                    break;
                case DeclineAttack d:
                    journal.Add(state.Impulse, "Commands", d.Parasites ? "StrikeDeclined" : "AttackDeclined", sq.Id.Value, sq.Side.Value, null,
                        d.Advantage, d.Threshold);
                    break;
                case SetInterceptShare i when i.Percent is >= 0 and <= 100:
                    sq.InterceptSharePercent = i.Percent;
                    break;
                case SetEnergyPriority e when e.Order.Distinct().Count() == e.Order.Count:
                    sq.EnergyPriority = [.. e.Order];
                    break;
                default:
                    ok = false;
                    break;
            }
        if (!ok) journal.Add(state.Impulse, "Commands", "CommandRejected", -1, command.Squadron.Value, null);
    }

    private static bool NeedsRoll(BattleState state, SquadronState sq, ISquadronCommand command, out bool engagement)
    {
        engagement = false;
        switch (command)
        {
            case SetMission m:
                return m.Mission != sq.Mission || !m.Waypoints.SequenceEqual(sq.Waypoints);
            case SetPosture p:
                return p.Posture != sq.Posture;
            case SetEmission e:
                return e.Emission != sq.Emission;
            case DetachShip d:
                return state.Ships.FirstOrDefault(x => x.Id == d.Detached) is { Detached: false };
            case SetManeuver m:
                engagement = !sq.Engaged && m.TrackId is not null;
                return engagement || (!sq.Broken && m.Maneuver != sq.Maneuver);
            default:
                return false;
        }
    }

    /// <summary>
    /// Mouvement vectoriel hexagonal (n° 1361) : la rotation est libre entre les six faces ; la poussée, le long de
    /// l'axe de la proue (n° 787), change la vitesse d'un nombre entier d'hexagones par impulse, le reste étant reporté ;
    /// la vitesse est conservée (inertie), puis le vaisseau avance de son vecteur. Pas de mécanique orbitale.
    /// </summary>
    private static void Move(BattleState state, List<ShipState> ships, Dictionary<ShipId, SetThrust> orders, BattleJournal journal)
    {
        var before = ships.ToDictionary(s => s.Id.Value, s => s.Hex);
        foreach (var ship in ships)
        {
            if (orders.TryGetValue(ship.Id, out var order))
            {
                ship.Facing = Hex.FaceOfAngle(order.Heading);
                double acceleration = ship.Mass > 0 ? ship.Thrust * order.Throttle / ship.Mass : 0;
                ship.ThrustCredit += (int)Math.Round(acceleration * ThrustCreditPerHex);
                int gained = ship.ThrustCredit / ThrustCreditPerHex;
                ship.ThrustCredit -= gained * ThrustCreditPerHex;
                ship.Speed += Hex.Directions[ship.Facing] * gained;
            }
            ship.Hex += ship.Speed;
            journal.Add(state.Impulse, "Movement", "Moved", ship.Id.Value, -1, null,
                ship.Hex.Q, ship.Hex.R, ship.Speed.Q, ship.Speed.R, ship.Facing);
        }
        Stacks.Align(state, ships, before, journal);
        Squadrons.CheckExits(state, ships, journal);
    }

    /// <summary>Durée sans coup porté (bouclier ou case) qui fait d'une fin à la limite d'impulses un point mort : un step.</summary>
    public const int StalemateImpulses = UniversalClock.ImpulsesPerStep;

    /// <summary>
    /// Fin (n° 71, 122, P15). Deux camps ennemis, sans posture déclarée : avec un défenseur, l'attaquant gagne quand
    /// plus aucun vaisseau armé du défenseur n'est en ligne, et le défenseur quand l'attaquant n'a plus de vaisseau en
    /// ligne ou à la limite d'impulses ; sans défenseur, le dernier camp en ligne gagne ; à la limite, personne.
    /// Plusieurs camps ou postures déclarées (n° 1829) : la bataille finit quand plus aucune paire de camps ennemis n'a
    /// de vaisseau armé en ligne (les deux camps en ligne, l'un au moins armé) ; un neutre ne l'entretient que si un
    /// camp armé le vise en feu libre (n° 1930). Un camp
    /// qui n'a plus d'ennemi en ligne voit finir son engagement, au journal, pendant que les autres combattent.
    /// Point mort (n° 1687) : à la limite d'impulses, si plus aucun coup n'a porté depuis plus d'un step,
    /// la bataille n'est une victoire pour personne, même avec un défenseur (raison « Stalemate »).
    /// Chaque issue porte celle de chaque camp (n° 1832), journalisée en « SideOutcome ».
    /// </summary>
    private static BattleOutcome? CheckEnd(BattleState state, BattleJournal journal)
    {
        var active = state.Ships.Where(s => s.Status == ShipStatus.Active).ToList();
        var allSides = state.Ships.Select(s => s.Side).Distinct().OrderBy(s => s.Value).ToList();
        BattleOutcome? outcome = null;
        if (state.Relations.IsDefault && allSides.Count <= 2)
            outcome = TwoSidedEnd(state, journal, active);
        else
        {
            var inLine = active.Select(s => s.Side).Distinct().OrderBy(s => s.Value).ToList();
            // Un neutre visé en feu libre entretient aussi la bataille (n° 1930) : la paire ne passe ennemie qu'au premier tir.
            bool Threatens(SideId a, SideId b) => state.Relations.MayFire(a, b) && active.Any(s => s.Side == a && IsArmed(s));
            bool Live(SideId a, SideId b) => Threatens(a, b) || Threatens(b, a);
            var engaged = inLine.Where(a => inLine.Any(b => b != a && Live(a, b))).ToList();
            if (engaged.Count == 0)
                outcome = inLine.Count switch
                {
                    0 => new BattleOutcome(null, "MutualDestruction"),
                    1 => new BattleOutcome(inLine[0], "LastSideStanding"),
                    _ => new BattleOutcome(null, "NoEnemyInLine"),
                };
            else if (state.Impulse >= state.MaxImpulses)
                outcome = new BattleOutcome(null, IsStalemate(state, journal) ? "Stalemate" : "ImpulseLimit");
            else
                foreach (var side in inLine.Where(a => !engaged.Contains(a) && state.EngagementsEnded.Add(a.Value)))
                    journal.Add(state.Impulse, "End", "EngagementEnded", side.Value, -1, null);
        }
        if (outcome is null) return null;

        journal.Add(state.Impulse, "End", "BattleEnded", outcome.Winner?.Value ?? -1, -1, null);
        var results = new List<SideResult>();
        foreach (var side in allSides)
        {
            int inflicted = state.Losses.Where(kv => kv.Key.By == side.Value).Sum(kv => kv.Value);
            int suffered = state.Losses.Where(kv => kv.Key.Victim == side.Value).Sum(kv => kv.Value);
            var role = state.Defender is null ? BattleRole.None : state.IsDefending(side) ? BattleRole.Defender : BattleRole.Attacker;
            var result = new SideResult(side, role, inflicted, suffered, SideResult.Judge(inflicted, suffered));
            results.Add(result);
            journal.Add(state.Impulse, "End", "SideOutcome", side.Value, -1, null, inflicted, suffered, (int)result.Tactical, (int)role);
        }
        return outcome with { Sides = results };
    }

    private static BattleOutcome? TwoSidedEnd(BattleState state, BattleJournal journal, List<ShipState> active)
    {
        if (state.Defender is { } defender)
        {
            bool defenderArmed = active.Any(s => s.Side == defender && IsArmed(s));
            bool attackerPresent = active.Any(s => s.Side != defender);
            if (!attackerPresent) return new BattleOutcome(defender, "AttackerRepelled");
            if (!defenderArmed) return new BattleOutcome(active.First(s => s.Side != defender).Side, "DefenderEliminated");
            if (state.Impulse >= state.MaxImpulses)
                return IsStalemate(state, journal) ? new BattleOutcome(null, "Stalemate") : new BattleOutcome(defender, "ImpulseLimit");
            return null;
        }
        var sides = active.Select(s => s.Side).Distinct().ToList();
        if (sides.Count == 1 && state.Ships.Select(s => s.Side).Distinct().Count() > 1)
            return new BattleOutcome(sides[0], "LastSideStanding");
        if (sides.Count == 0) return new BattleOutcome(null, "MutualDestruction");
        if (state.Impulse >= state.MaxImpulses)
            return new BattleOutcome(null, IsStalemate(state, journal) ? "Stalemate" : "ImpulseLimit");
        return null;
    }

    /// <summary>Plus aucun coup (bouclier touché ou case détruite) depuis plus de <see cref="StalemateImpulses"/> impulses.</summary>
    private static bool IsStalemate(BattleState state, BattleJournal journal)
    {
        int lastBlow = 0;
        foreach (var e in journal.Events)
            if (e.Type is "ShieldHit" or "CellDestroyed" && e.Impulse > lastBlow) lastBlow = e.Impulse;
        return state.Impulse - lastBlow > StalemateImpulses;
    }

    /// <summary>Armé : au moins une arme vivante, ou une baie vivante avec des parasites à bord.</summary>
    public static bool IsArmed(ShipState ship) =>
        ship.Components.Any(m => m.Functional && m.Weapon is not null)
        || (ship.Hangar.Any(h => h.Ready + h.Rearming.Count > 0) && ship.Components.Any(m => m.Functional && m.Def.EffectsOf<Definitions.Bay>().Any()));
}
