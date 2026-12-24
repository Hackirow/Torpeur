namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;

/// <summary>
/// Phase 7 : vecteurs. Salves et essaims sont des pions à part sur la grille (n° 1368) : ils avancent d'hexagone en
/// hexagone, portées et distances comptées en hexagones, et une salve frappe au contact, dans l'hexagone de sa cible.
/// Les salves et essaims se déplacent ; les tirs gardés pour l'interception et les chasseurs
/// en protection ou en supériorité tirent sur les salves et essaims à portée, chaque dégât détruisant un missile
/// ou retirant un point de résistance à un parasite (n° 47, 103). Les salves arrivées frappent ; les parasites en
/// frappe tirent sur leur vaisseau ; tous rentrent quand leur endurance ou leurs salves s'épuisent (n° 655).
/// Un parasite qui n'a pas regagné une baie à temps est perdu.
/// </summary>
public static class Vectors
{
    /// <summary>Distance à laquelle la reconnaissance se tient de la piste ou du point éclairé (Retenu CODE).</summary>
    public const int ReconStandoff = 100;
    /// <summary>La supériorité se tient à ce multiple de sa portée devant la piste, entre elle et son porteur (Retenu CODE).</summary>
    public const int SuperiorityStandoffRanges = 2;

    public static List<PendingHit> Apply(BattleState state, BattleJournal journal)
    {
        var hits = new List<PendingHit>();
        var ships = state.Ships.ToDictionary(s => s.Id);
        foreach (var swarm in state.Swarms.OrderBy(s => s.Id.Value)) Move(state, swarm, ships);
        Intercept(state, ships, journal);
        foreach (var swarm in state.Swarms.OrderBy(s => s.Id.Value).ToList())
        {
            if (swarm.Count == 0) continue;
            if (swarm.IsMissile) Strike(state, swarm, ships, hits, journal);
            else Attack(state, swarm, ships, hits, journal);
        }
        foreach (var gone in state.Swarms.Where(s => s.Count == 0).ToList())
        {
            state.Swarms.Remove(gone);
        }
        return hits;
    }

    private static bool Alive(Dictionary<ShipId, ShipState> ships, ShipId? id, out ShipState ship)
    {
        ship = null!;
        return id is { } i && ships.TryGetValue(i, out ship!) && ship.Status == ShipStatus.Active;
    }

    private static void Move(BattleState state, SwarmState swarm, Dictionary<ShipId, ShipState> ships)
    {
        swarm.ImpulsesLeft--;
        // N° 1693 : une salve garde pour origine son point de lancement (CameFrom, posé au lancement) ; elle frappe la
        // face tournée vers lui et ne choisit pas de point faible.
        int pace = swarm.Pace;
        if (swarm.IsMissile)
        {
            // Guidée : la salve se recale sur l'hexagone courant de sa cible. Non guidée : ligne droite, sauf si la
            // cible est à sa portée d'un impulse, où son autodirecteur la mène au contact (précision réduite).
            bool targetAlive = Alive(ships, swarm.Target, out var target);
            bool guided = swarm.GuidedBy is { } g && Alive(ships, g, out var guide) && Launch.GuidanceCapacity(guide) > 0 && targetAlive;
            if (!guided) swarm.GuidedBy = null;
            if (targetAlive && (guided || swarm.Hex.DistanceTo(target.Hex) <= pace))
                swarm.Speed = swarm.Hex.StepToward(target.Hex, pace) - swarm.Hex;
            swarm.Hex += swarm.Speed;
            return;
        }

        var parasite = swarm.Parasite!;
        bool carrierAlive = Alive(ships, swarm.Carrier, out var carrier);
        Hex? destination = null;
        int range = swarm.Weapons.Count > 0 ? (int)swarm.Weapons.Min(w => w.Range) : 0;
        if (swarm.Returning) destination = carrierAlive ? carrier.Hex : null;
        else switch (swarm.Mission)
        {
            case ParasiteMission.Strike when Alive(ships, swarm.Target, out var t):
                destination = AttackPosition(swarm.Hex, t, range / 2);
                break;
            case ParasiteMission.Protect:
                destination = swarm.Area ?? (carrierAlive ? carrier.Hex : null);
                break;
            case ParasiteMission.Superiority when TrackPosition(state, swarm) is { } prey:
                // Devant la piste, côté porteur : les parasites ennemis qui en sortent passent par là.
                var anchor = carrierAlive ? carrier.Hex : swarm.Hex;
                destination = Standoff(anchor, prey, range * SuperiorityStandoffRanges);
                break;
            case ParasiteMission.Recon when (TrackPosition(state, swarm) ?? swarm.Area) is { } spot:
                destination = Standoff(swarm.Hex, spot, ReconStandoff);
                break;
            default:
                destination = carrierAlive ? carrier.Hex : null;
                break;
        }
        if (destination is { } dest)
        {
            var next = swarm.Hex.StepToward(dest, pace);
            swarm.Speed = next - swarm.Hex;
            swarm.Hex = next;
        }
        else swarm.Speed = Hex.Zero;
    }

    /// <summary>
    /// Poste de frappe d'un parasite (n° 1693) : il ajuste son approche pour frapper une face sans déflecteur (n° 1360),
    /// à la distance voulue devant la proue ou derrière la poupe de sa cible. Retenu (CODE) : le plus proche des deux
    /// postes, et au moins à 1 case pour rester hors de l'hexagone de la cible. Une station a un déflecteur sur chaque
    /// flanc (n° 1367) : le parasite l'attaque par le plus court chemin, comme avant.
    /// </summary>
    private static Hex AttackPosition(Hex from, ShipState target, int standoff)
    {
        if (target.Design.IsStation) return Standoff(from, target.Hex, standoff);
        int reach = Math.Max(1, standoff);
        var bow = target.Hex + Hex.Directions[Hex.NormalizeFace(target.Facing)] * reach;
        var stern = target.Hex + Hex.Directions[Hex.NormalizeFace(target.Facing + 3)] * reach;
        return from.DistanceTo(stern) < from.DistanceTo(bow) ? stern : bow;
    }

    /// <summary>Hexagone à la distance voulue de la cible, sur la droite qui vient de l'origine.</summary>
    private static Hex Standoff(Hex from, Hex to, int standoff)
    {
        int distance = from.DistanceTo(to);
        return distance > standoff ? from.StepToward(to, distance - standoff) : from;
    }

    /// <summary>Dernier hexagone connu de la piste suivie, lu dans la table de contacts du camp (pas l'état vrai).</summary>
    private static Hex? TrackPosition(BattleState state, SwarmState swarm) =>
        swarm.TrackId is { } id && state.ContactsOf(swarm.Side).Find(id) is { LastSeenImpulse: > 0 } c && !c.IsGhost(state.Impulse)
            ? c.LastHex : null;

    private static void Intercept(BattleState state, Dictionary<ShipId, ShipState> ships, BattleJournal journal)
    {
        foreach (var ship in ships.Values.Where(s => s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value))
        {
            var rng = new RngStream(state.Seed, DrawPurpose.Interception, state.Impulse, ship.Id.Value);
            for (int index = 0; index < ship.Components.Length; index++)
            {
                var module = ship.Components[index];
                for (int shot = 0; shot < module.ReservedShots; shot++)
                {
                    var w = module.Weapon!;
                    var swarm = Nearest(state, ship.Side, ship.Hex, w.Range, p => Fire.InArc(ship, module, p));
                    if (swarm is null) break;
                    Shoot(state, w, ship.Hex, swarm, ref rng, journal, ship.Id.Value);
                }
            }
        }
        // Chasseurs en protection ou en supériorité (n° 655) : ils interceptent ce qui passe à portée ;
        // la supériorité tire d'abord sur les parasites, la protection sur le plus proche.
        foreach (var escort in state.Swarms.Where(s => !s.IsMissile && s.Mission is ParasiteMission.Protect or ParasiteMission.Superiority
                                                       && !s.Returning && s.Count > 0 && s.ShotsLeft > 0)
                     .OrderBy(s => s.Id.Value).ToList())
        {
            var rng = new RngStream(state.Seed, DrawPurpose.Interception, state.Impulse, 1_000_000 + escort.Id.Value);
            bool fired = false;
            foreach (var w in escort.Weapons.Where(w => w.CanIntercept))
                for (int unit = 0; unit < escort.Count * w.ShotsPerImpulse; unit++)
                {
                    var prey = (escort.Mission == ParasiteMission.Superiority
                                   ? Nearest(state, escort.Side, escort.Hex, w.Range, _ => true, parasitesOnly: true) : null)
                               ?? Nearest(state, escort.Side, escort.Hex, w.Range, _ => true);
                    if (prey is null) break;
                    Shoot(state, w, escort.Hex, prey, ref rng, journal, -1 - escort.Id.Value);
                    fired = true;
                }
            if (fired) escort.ShotsLeft--;
        }
    }

    internal static SwarmState? Nearest(BattleState state, SideId side, Hex from, double range, Func<Hex, bool> inArc,
        bool parasitesOnly = false) =>
        state.Swarms.Where(s => s.Side != side && state.Relations.MayFire(side, s.Side) && s.Count > 0 && from.DistanceTo(s.Hex) <= range && inArc(s.Hex)
                                && (!parasitesOnly || !s.IsMissile))
            .OrderBy(s => from.DistanceTo(s.Hex)).ThenBy(s => s.Id.Value).FirstOrDefault();

    private static void Shoot(BattleState state, WeaponDef w, Hex from, SwarmState prey, ref RngStream rng, BattleJournal journal, int source)
    {
        int distance = from.DistanceTo(prey.Hex);
        double attenuation = w.Family == WeaponFamily.Cannon ? 1 - w.Falloff * distance / w.Range : 1;
        double p = Math.Clamp(w.Accuracy * attenuation * (1 - prey.Evasion), Fire.MinChance, Fire.MaxChance);
        if (!rng.Chance(p)) return;
        int killed = prey.TakeHits(Fire.HullDestructionAt(w, distance));
        journal.Add(state.Impulse, "Vectors", "Intercepted", source, prey.Id.Value, null, killed, prey.Count);
    }

    private static void Strike(BattleState state, SwarmState salvo, Dictionary<ShipId, ShipState> ships, List<PendingHit> hits, BattleJournal journal)
    {
        var missile = salvo.Missile!;
        if (!Alive(ships, salvo.Target, out var target))
        {
            salvo.Count = 0;
            journal.Add(state.Impulse, "Vectors", "SalvoLost", salvo.Side.Value, salvo.Id.Value, null);
            return;
        }
        // Portée 0 (n° 1368) : la salve frappe dans l'hexagone de sa cible.
        if (salvo.Hex != target.Hex)
        {
            if (salvo.ImpulsesLeft <= 0)
            {
                salvo.Count = 0;
                journal.Add(state.Impulse, "Vectors", "SalvoLost", salvo.Side.Value, salvo.Id.Value, null);
            }
            return;
        }
        var rng = new RngStream(state.Seed, DrawPurpose.Hit, state.Impulse, 2_000_000 + salvo.Id.Value);
        double accuracy = missile.Accuracy * (salvo.GuidedBy is null ? missile.UnguidedFactor : 1);
        var weapon = AsWeapon(missile);
        for (int i = 0; i < salvo.Count; i++)
        {
            double p = Math.Clamp(accuracy * Fire.SizeFactor(target) * (1 - Fire.Evasion(target)), Fire.MinChance, Fire.MaxChance);
            bool hit = rng.Chance(p);
            var e = journal.Add(state.Impulse, "Vectors", hit ? "MissileHit" : "MissileMiss", salvo.Side.Value, target.Id.Value, null, salvo.Id.Value, p);
            if (hit) hits.Add(new PendingHit(salvo.Carrier ?? target.Id, target.Id, weapon, salvo.CameFrom, missile.HullDestruction, e, salvo.Side));
        }
        salvo.Count = 0;
    }

    private static void Attack(BattleState state, SwarmState swarm, Dictionary<ShipId, ShipState> ships, List<PendingHit> hits, BattleJournal journal)
    {
        var parasite = swarm.Parasite!;
        // Retour : juste assez d'endurance pour rentrer ; frappe sans cible ou sans salves ; chasseurs sans salves.
        bool carrierAlive = Alive(ships, swarm.Carrier, out var carrier);
        if (!swarm.Returning)
        {
            int impulsesHome = carrierAlive ? (swarm.Hex.DistanceTo(carrier.Hex) + swarm.Pace - 1) / swarm.Pace : 0;
            bool spent = swarm.Mission switch
            {
                ParasiteMission.Strike => !Alive(ships, swarm.Target, out _) || swarm.ShotsLeft <= 0,
                ParasiteMission.Protect or ParasiteMission.Superiority => parasite.ShotsPerSortie > 0 && swarm.ShotsLeft <= 0,
                _ => false,
            };
            if (spent || swarm.ImpulsesLeft <= impulsesHome + 1)
            {
                swarm.Returning = true;
                journal.Add(state.Impulse, "Vectors", "ParasitesReturning", swarm.Side.Value, swarm.Id.Value, null, swarm.Count);
            }
        }

        if (swarm.Mission == ParasiteMission.Strike && !swarm.Returning && swarm.ShotsLeft > 0 && Alive(ships, swarm.Target, out var target))
        {
            var table = state.ContactsOf(swarm.Side);
            var level = table.Find(target.Id.Value) is { } c && !c.IsGhost(state.Impulse) ? c.Level : ContactLevel.Detected;
            var rng = new RngStream(state.Seed, DrawPurpose.Hit, state.Impulse, 3_000_000 + swarm.Id.Value);
            bool fired = false;
            int distance = swarm.Hex.DistanceTo(target.Hex);
            foreach (var w in swarm.Weapons)
            {
                if (distance > w.Range) continue;
                for (int unit = 0; unit < swarm.Count * w.ShotsPerImpulse; unit++)
                {
                    double attenuation = w.Family == WeaponFamily.Cannon ? 1 - w.Falloff * distance / w.Range : 1;
                    double p = Math.Clamp(w.Accuracy * attenuation * Fire.SizeFactor(target) * (1 - Fire.Evasion(target)) * Fire.ContactFactor(level),
                        Fire.MinChance, Fire.MaxChance);
                    bool hit = rng.Chance(p);
                    var e = journal.Add(state.Impulse, "Vectors", hit ? "ParasiteHit" : "ParasiteMiss", swarm.Side.Value, target.Id.Value, null, swarm.Id.Value, p);
                    state.Relations.FireReceived(state.Impulse, swarm.Side, target.Side, e, journal);
                    if (hit) hits.Add(new PendingHit(swarm.Carrier ?? target.Id, target.Id, w, swarm.Hex, Fire.HullDestructionAt(w, distance), e, swarm.Side));
                    fired = true;
                }
            }
            if (fired) swarm.ShotsLeft--;
        }

        // Appontage : au contact du porteur, dans son hexagone, l'essaim rentre en baie et se réarme.
        if (swarm.Returning && carrierAlive && swarm.Hex == carrier.Hex)
        {
            var entry = carrier.Hangar.FirstOrDefault(h => h.Def.Id == parasite.Id);
            if (entry is not null)
            {
                // Réarmement au rythme de l'équipage du porteur (n° 1702).
                int rearm = CrewExperience.RearmImpulses(parasite.RearmImpulses, carrier.Experience);
                for (int i = 0; i < swarm.Count; i++) entry.Rearming.Add(rearm);
                journal.Add(state.Impulse, "Vectors", "ParasitesDocked", swarm.Side.Value, swarm.Id.Value, null, swarm.Count, rearm);
                swarm.Count = 0;
                return;
            }
        }
        if (swarm.ImpulsesLeft <= 0)
        {
            journal.Add(state.Impulse, "Vectors", "ParasitesLost", swarm.Side.Value, swarm.Id.Value, null, swarm.Count);
            swarm.Count = 0;
        }
    }

    /// <summary>Un missile frappe comme une arme : mêmes règles de bouclier et d'armure.</summary>
    public static WeaponDef AsWeapon(MissileDef m) =>
        new(m.Id, WeaponFamily.Launcher, m.ShieldDisruption, m.Penetration, m.HullDestruction, m.Speed * m.EnduranceImpulses,
            m.Accuracy, 0, 0, 1, 0, false);
}
