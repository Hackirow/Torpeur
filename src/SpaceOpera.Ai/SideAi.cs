namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>
/// IA à trois couches (n° 11, 371), Retenu (CODE) :
/// <list type="bullet">
/// <item>mission : sans contact, l'escadre suit sa mission (écran, patrouille, éclairage, engagement, défense) ;
/// avec un contact, elle choisit sa manœuvre selon sa posture ;</item>
/// <item>escadre : piste commune (tir concentré) et vitesse voulue de chaque vaisseau selon la manœuvre ;</item>
/// <item>vaisseau : poussée et cap, flanc engagé, piste visée, sorties de parasites par mission (n° 655).</item>
/// </list>
/// Elle ne lit que la vue de son camp. Toutes les décisions sont déterministes (aucun tirage).
/// </summary>
public sealed class SideAi(SideId side) : IBattleAi
{
    /// <summary>Un contact non revu depuis plus de ce nombre de rounds n'est plus une menace à poursuivre.</summary>
    public const int ThreatMemoryRounds = 5;
    /// <summary>Vitesse de croisière : 10 rounds de pleine poussée.</summary>
    public const double CruiseRounds = 10;
    /// <summary>Distance de tir voulue en fraction de la portée de la meilleure arme directe.</summary>
    public const double PreferredRangeShare = 0.8;
    /// <summary>Distance à laquelle un point de passage est atteint.</summary>
    public const double WaypointReach = 15;

    public SideId Side => side;

    /// <summary>Mémoire propre de l'IA : point de passage courant de chaque escadre en patrouille.</summary>
    private readonly Dictionary<SquadronId, int> _patrolLeg = [];

    public IReadOnlyList<ICommand> Decide(SideView view)
    {
        var commands = new List<ICommand>();
        var threats = view.Contacts.Tracks
            .Where(c => c.LastSeenRound > 0 && view.Round - c.LastSeenRound <= ThreatMemoryRounds)
            .ToList();

        foreach (var sq in view.Squadrons)
        {
            var ships = view.OwnShips.Where(s => s.Squadron == sq.Id).ToList();
            if (ships.Count == 0) continue;
            var centroid = Centroid(ships);

            // Couche mission : manœuvre et piste.
            var target = PickTarget(sq, threats, centroid);
            Maneuver maneuver = sq.Broken ? Maneuver.Disengage
                : target is null ? sq.Maneuver
                : sq.Mission == Mission.Pursue ? Maneuver.Close // poursuite : on referme, quelle que soit la posture (n° 642)
                : ManeuverFor(sq.Posture, ships, target, centroid);
            if (maneuver != sq.Maneuver || target?.TrackId != sq.TargetTrack)
                commands.Add(new SetManeuver(sq.Id, maneuver, target?.TrackId));

            // Les vaisseaux exécutent l'ordre accepté par l'escadre, pas celui qui vient d'être donné : un ordre
            // passe après le jet de commandement (n° 645, 646), et un échec le retarde d'un round.
            var acceptedManeuver = sq.Broken ? Maneuver.Disengage : sq.Maneuver;
            var acceptedTarget = sq.TargetTrack is { } t ? threats.FirstOrDefault(c => c.TrackId == t) : null;
            maneuver = acceptedManeuver;
            target = acceptedTarget;
            Vec2? goal = target is null && !sq.Broken ? MissionGoal(view, sq, centroid, _patrolLeg) : null;

            // Couches escadre et vaisseau.
            foreach (var ship in ships)
            {
                commands.AddRange(ShipOrders(view, ship, maneuver, target, goal, threats));
                if (!sq.Broken) commands.AddRange(ParasiteOrders(view, sq, ship, target));
            }
        }
        return commands;
    }

    private static Contact? PickTarget(SquadronState sq, List<Contact> threats, Vec2 centroid)
    {
        if (sq.TargetTrack is { } t && threats.FirstOrDefault(c => c.TrackId == t) is { } kept) return kept;
        return threats.OrderBy(c => (c.LastPosition - centroid).Length).ThenBy(c => c.TrackId).FirstOrDefault();
    }

    /// <summary>Posture : agressive referme, équilibrée croise le T si ses vaisseaux portent des armes de flanc, prudente ouvre.</summary>
    private static Maneuver ManeuverFor(Posture posture, List<ShipState> ships, Contact target, Vec2 centroid)
    {
        double range = ships.Max(PreferredRange);
        double distance = (target.LastPosition - centroid).Length;
        bool flankGuns = ships.Any(s => s.Modules.Any(m => m.Alive && m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank));
        return posture switch
        {
            Posture.Aggressive => Maneuver.Close,
            Posture.Balanced => flankGuns ? Maneuver.CrossT : Maneuver.HoldRange,
            _ => distance < range ? Maneuver.Open : Maneuver.HoldRange,
        };
    }

    /// <summary>But sans contact, selon la mission (n° 371).</summary>
    private static Vec2? MissionGoal(SideView view, SquadronState sq, Vec2 centroid, Dictionary<SquadronId, int> legs)
    {
        Vec2? anchor = sq.Waypoints.Count > 0 ? sq.Waypoints[0] : null;
        Vec2? threat = view.Emergence is { } z && z.Side != view.Side ? z.Center
            : view.Contacts.Tracks.OrderByDescending(c => c.LastSeenRound).ThenBy(c => c.TrackId)
                .Select(c => (Vec2?)c.LastPosition).FirstOrDefault();
        switch (sq.Mission)
        {
            case Mission.Patrol when sq.Waypoints.Count > 0:
                int leg = legs.GetValueOrDefault(sq.Id);
                if ((sq.Waypoints[leg % sq.Waypoints.Count] - centroid).Length <= WaypointReach) legs[sq.Id] = ++leg;
                return sq.Waypoints[leg % sq.Waypoints.Count];
            case Mission.Screen when threat is { } th:
                var home = anchor ?? centroid;
                return home + (th - home) * 0.5;
            case Mission.Scout or Mission.Engage or Mission.Pursue:
                return threat ?? anchor;
            default:
                return anchor;
        }
    }

    private static IEnumerable<ICommand> ShipOrders(SideView view, ShipState ship, Maneuver maneuver,
        Contact? target, Vec2? goal, List<Contact> threats)
    {
        // Une station ne se déplace pas et sert tous ses côtés (n° 687) : elle désigne sa cible et tourne d'un quart
        // de tour quand le côté exposé s'abîme, selon le tempérament de l'officier (n° 758).
        if (ship.Design.IsStation)
        {
            if (target is not null)
            {
                yield return new FireAt(ship.Id, target.TrackId);
                var temperament = view.Squadrons.FirstOrDefault(s => s.Id == ship.Squadron)?.Commander.Temperament ?? Temperament.Prudent;
                int quarters = StationRotation.Advice(ship, target.LastPosition, temperament);
                if (quarters != 0) yield return new RotateStation(ship.Id, quarters);
            }
            yield break;
        }
        double accel = MaxAcceleration(ship);
        double vmax = accel * CruiseRounds;
        Vec2 desired = Vec2.Zero; // arrêt par défaut
        Vec2? aim = null;

        if (maneuver == Maneuver.Disengage)
        {
            Vec2? exit = view.ExitPoints.OrderBy(p => (p - ship.Position).Length).Select(p => (Vec2?)p).FirstOrDefault();
            if (exit is { } e) desired = Toward(e - ship.Position, vmax);
            else if (target is not null) desired = Toward(ship.Position - target.LastPosition, vmax);
        }
        else if (target is not null)
        {
            var predicted = target.LastPosition + target.LastVelocity * Math.Max(1, view.Round - target.LastSeenRound + 1);
            var r = predicted - ship.Position;
            double d = r.Length;
            double range = PreferredRange(ship);
            double standoff = maneuver switch
            {
                Maneuver.Close => range * 0.5,
                Maneuver.Open => range * 1.5,
                _ => range,
            };
            var unit = d > 1e-9 ? r * (1 / d) : new Vec2(1, 0);
            double radial = Math.Clamp((d - standoff) / 3, -vmax, vmax);
            desired = target.LastVelocity + unit * radial;
            if (maneuver == Maneuver.CrossT) desired += new Vec2(-unit.Y, unit.X) * (vmax * 0.5);
            // Plafond de vitesse : sans lui, deux escadres qui recopient chacune la vitesse de l'autre
            // s'emballent (rétroaction) et sortent de la carte sans jamais se battre.
            if (desired.Length > vmax) desired = desired * (vmax / desired.Length);
            aim = predicted;
        }
        else if (goal is { } g)
        {
            var r = g - ship.Position;
            desired = Toward(r, Math.Min(vmax, r.Length / 3));
        }

        // Couche vaisseau : corriger la vitesse, sinon présenter les armes.
        var dv = desired - ship.Velocity;
        double heading = ship.Heading, throttle = 0;
        if (accel > 0 && dv.Length > 0.25 * accel)
        {
            heading = Math.Atan2(dv.Y, dv.X);
            throttle = Math.Clamp(dv.Length / accel, 0, 1);
        }
        else if (aim is { } a)
        {
            heading = FacingFor(ship, a);
        }
        yield return new SetThrust(ship.Id, throttle, heading);

        if (aim is { } p && target is not null)
        {
            var exposed = Arcs.ExposedSector(ship.Position, ship.Heading, ship.Rolled, p);
            var flank = exposed is Sector.Port or Sector.Starboard ? exposed : BestFlank(ship);
            if (flank != ship.EngagedFlank) yield return new EngageFlank(ship.Id, flank);
            yield return new FireAt(ship.Id, target.TrackId);
        }
    }

    /// <summary>
    /// Sorties de parasites, par catégorie (n° 655, Retenu CODE). Bombardiers : frappe sur la piste visée à portée.
    /// Chasseurs : supériorité face à un porteur classé (ses parasites sortiront de là), sinon protection du porteur ;
    /// toujours protection en posture prudente. Reconnaissance : une sortie à la fois, vers la piste visée tant
    /// qu'elle n'est pas identifiée, sinon vers la menace supposée (zone d'émersion, dernier contact).
    /// </summary>
    private static IEnumerable<ICommand> ParasiteOrders(SideView view, SquadronState sq, ShipState ship, Contact? target)
    {
        foreach (var entry in ship.Hangar.Where(h => h.Ready > 0))
        {
            double reach = entry.Def.Speed * entry.Def.EnduranceRounds / 2;
            double? distance = target is null ? null : (target.LastPosition - ship.Position).Length;
            switch (entry.Def.Role)
            {
                case ParasiteRole.Bomber when distance <= reach:
                    yield return new LaunchParasites(ship.Id, entry.Def.Id, entry.Ready, ParasiteMission.Strike, target!.TrackId);
                    break;
                case ParasiteRole.Fighter when distance <= reach:
                    bool superiority = sq.Posture != Posture.Cautious && target!.Hull == HullCategory.Carrier;
                    yield return superiority
                        ? new LaunchParasites(ship.Id, entry.Def.Id, entry.Ready, ParasiteMission.Superiority, target!.TrackId)
                        : new LaunchParasites(ship.Id, entry.Def.Id, entry.Ready, ParasiteMission.Protect);
                    break;
                case ParasiteRole.Recon when !view.OwnSwarms.Any(s => s.Carrier == ship.Id && s.Mission == ParasiteMission.Recon):
                    if (target is { Level: < ContactLevel.Identified } && distance <= reach)
                        yield return new LaunchParasites(ship.Id, entry.Def.Id, 1, ParasiteMission.Recon, target.TrackId);
                    else if (target is null && SuspectedThreat(view) is { } spot && (spot - ship.Position).Length <= reach)
                        yield return new LaunchParasites(ship.Id, entry.Def.Id, 1, ParasiteMission.Recon, Area: spot);
                    break;
            }
        }
    }

    /// <summary>Menace supposée sans contact frais : zone d'émersion adverse, sinon dernier contact connu.</summary>
    private static Vec2? SuspectedThreat(SideView view) =>
        view.Emergence is { } z && z.Side != view.Side ? z.Center
        : view.Contacts.Tracks.Where(c => c.LastSeenRound > 0).OrderByDescending(c => c.LastSeenRound).ThenBy(c => c.TrackId)
            .Select(c => (Vec2?)c.LastPosition).FirstOrDefault();

    /// <summary>Cap qui présente les armes : le flanc le mieux armé si le vaisseau en porte, sinon la proue.</summary>
    private static double FacingFor(ShipState ship, Vec2 aim)
    {
        var r = aim - ship.Position;
        double bearing = Math.Atan2(r.Y, r.X);
        bool flankGuns = ship.Modules.Any(m => m.Alive && m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank);
        if (!flankGuns) return bearing;
        // Bâbord est à +90° du cap (repère direct), tribord à −90° ; l'inversion les échange (n° 81).
        bool portBest = BestFlank(ship) == Sector.Port;
        if (ship.Rolled) portBest = !portBest;
        return portBest ? bearing - Math.PI / 2 : bearing + Math.PI / 2;
    }

    private static Sector BestFlank(ShipState ship)
    {
        int Count(Sector s) => ship.Modules.Count(m => m.Alive && m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank && m.Sector == s);
        return Count(Sector.Starboard) > Count(Sector.Port) ? Sector.Starboard : Sector.Port;
    }

    public static double PreferredRange(ShipState ship)
    {
        var ranges = ship.Modules.Where(m => m.Alive && m.Weapon is { IsDirect: true }).Select(m => m.Weapon!.Range).ToList();
        return ranges.Count == 0 ? 50 : ranges.Max() * PreferredRangeShare;
    }

    public static double MaxAcceleration(ShipState ship)
    {
        if (ship.Mass <= 0) return 0;
        if (ship.Modules.Length == 0) return ship.Thrust / ship.Mass;
        double thrust = ship.Modules.Where(m => m.Alive)
            .Sum(m => (double)m.Def.EffectsOf<Thrust>().Sum(t => t.Amount) * m.EfficiencyPercent / 100);
        return thrust / ship.Mass;
    }

    private static Vec2 Centroid(List<ShipState> ships) =>
        ships.Aggregate(Vec2.Zero, (acc, s) => acc + s.Position) * (1.0 / ships.Count);

    private static Vec2 Toward(Vec2 r, double speed)
    {
        double d = r.Length;
        return d < 1e-9 ? Vec2.Zero : r * (speed / d);
    }
}
