namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;

/// <summary>
/// Phase 7 : vecteurs. Les salves et essaims se déplacent ; les tirs gardés pour l'interception et les chasseurs
/// d'escorte tirent sur les salves et essaims à portée, chaque dégât détruisant un missile ou retirant un point
/// de résistance à un parasite (n° 47, 103). Les salves arrivées frappent ; les parasites tirent, puis rentrent
/// quand leur endurance ou leurs salves s'épuisent. Un parasite qui n'a pas regagné une baie à temps est perdu.
/// </summary>
public static class Vectors
{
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

    private static Vec2 Toward(Vec2 from, Vec2 to, double step)
    {
        var d = to - from;
        double length = d.Length;
        return length <= step || length == 0 ? to : from + d * (step / length);
    }

    private static void Move(BattleState state, SwarmState swarm, Dictionary<ShipId, ShipState> ships)
    {
        swarm.RoundsLeft--;
        if (swarm.IsMissile)
        {
            // Guidée : la salve se recale sur la position courante de sa cible ; sinon, ligne droite.
            if (swarm.GuidedBy is { } g && Alive(ships, g, out var guide) && Launch.GuidanceCapacity(guide) > 0
                && Alive(ships, swarm.Target, out var target))
            {
                var d = target.Position - swarm.Position;
                if (d.Length > 0) swarm.Velocity = d * (swarm.Missile!.Speed / d.Length);
            }
            else swarm.GuidedBy = null;
            swarm.Position += swarm.Velocity;
            return;
        }

        var parasite = swarm.Parasite!;
        Vec2? destination = null;
        if (!swarm.Returning && Alive(ships, swarm.Target, out var t))
        {
            double standoff = swarm.Weapons.Count > 0 ? swarm.Weapons.Min(w => w.Range) / 2 : 0;
            var d = t.Position - swarm.Position;
            destination = d.Length > standoff ? t.Position - d * (standoff / d.Length) : swarm.Position;
        }
        else if (Alive(ships, swarm.Carrier, out var carrier)) destination = carrier.Position;
        if (destination is { } dest)
        {
            var next = Toward(swarm.Position, dest, parasite.Speed);
            swarm.Velocity = next - swarm.Position;
            swarm.Position = next;
        }
    }

    private static void Intercept(BattleState state, Dictionary<ShipId, ShipState> ships, BattleJournal journal)
    {
        foreach (var ship in ships.Values.Where(s => s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value))
        {
            var rng = new RngStream(state.Seed, DrawPurpose.Interception, state.Round, ship.Id.Value);
            for (int index = 0; index < ship.Modules.Length; index++)
            {
                var module = ship.Modules[index];
                for (int shot = 0; shot < module.ReservedShots; shot++)
                {
                    var w = module.Weapon!;
                    var swarm = Nearest(state, ship.Side, ship.Position, w.Range, p => Fire.InArc(ship, module, p));
                    if (swarm is null) break;
                    Shoot(state, w, ship.Position, swarm, ref rng, journal, ship.Id.Value);
                }
            }
        }
        // Chasseurs d'escorte : sans cible, ils interceptent ce qui approche.
        foreach (var escort in state.Swarms.Where(s => !s.IsMissile && s.Target is null && !s.Returning && s.Count > 0 && s.ShotsLeft > 0)
                     .OrderBy(s => s.Id.Value).ToList())
        {
            var rng = new RngStream(state.Seed, DrawPurpose.Interception, state.Round, 1_000_000 + escort.Id.Value);
            bool fired = false;
            foreach (var w in escort.Weapons.Where(w => w.CanIntercept))
                for (int unit = 0; unit < escort.Count * w.ShotsPerRound; unit++)
                {
                    var prey = Nearest(state, escort.Side, escort.Position, w.Range, _ => true);
                    if (prey is null) break;
                    Shoot(state, w, escort.Position, prey, ref rng, journal, -1 - escort.Id.Value);
                    fired = true;
                }
            if (fired) escort.ShotsLeft--;
        }
    }

    private static SwarmState? Nearest(BattleState state, SideId side, Vec2 from, double range, Func<Vec2, bool> inArc) =>
        state.Swarms.Where(s => s.Side != side && s.Count > 0 && (s.Position - from).Length <= range && inArc(s.Position))
            .OrderBy(s => (s.Position - from).Length).ThenBy(s => s.Id.Value).FirstOrDefault();

    private static void Shoot(BattleState state, WeaponDef w, Vec2 from, SwarmState prey, ref RngStream rng, BattleJournal journal, int source)
    {
        double distance = (prey.Position - from).Length;
        double attenuation = w.Family == WeaponFamily.Cannon ? 1 - w.Falloff * distance / w.Range : 1;
        double p = Math.Clamp(w.Accuracy * attenuation * (1 - prey.Evasion), Fire.MinChance, Fire.MaxChance);
        if (!rng.Chance(p)) return;
        int killed = prey.TakeHits(Fire.ModuleDamageAt(w, distance));
        journal.Add(state.Round, "Vectors", "Intercepted", source, prey.Id.Value, null, killed, prey.Count);
    }

    private static void Strike(BattleState state, SwarmState salvo, Dictionary<ShipId, ShipState> ships, List<PendingHit> hits, BattleJournal journal)
    {
        var missile = salvo.Missile!;
        if (!Alive(ships, salvo.Target, out var target))
        {
            salvo.Count = 0;
            journal.Add(state.Round, "Vectors", "SalvoLost", salvo.Side.Value, salvo.Id.Value, null);
            return;
        }
        if ((target.Position - salvo.Position).Length > missile.Speed)
        {
            if (salvo.RoundsLeft <= 0)
            {
                salvo.Count = 0;
                journal.Add(state.Round, "Vectors", "SalvoLost", salvo.Side.Value, salvo.Id.Value, null);
            }
            return;
        }
        var rng = new RngStream(state.Seed, DrawPurpose.Hit, state.Round, 2_000_000 + salvo.Id.Value);
        double accuracy = missile.Accuracy * (salvo.GuidedBy is null ? missile.UnguidedFactor : 1);
        var weapon = AsWeapon(missile);
        for (int i = 0; i < salvo.Count; i++)
        {
            double p = Math.Clamp(accuracy * Fire.SizeFactor(target) * (1 - Fire.Evasion(target)), Fire.MinChance, Fire.MaxChance);
            bool hit = rng.Chance(p);
            var e = journal.Add(state.Round, "Vectors", hit ? "MissileHit" : "MissileMiss", salvo.Side.Value, target.Id.Value, null, salvo.Id.Value, p);
            if (hit) hits.Add(new PendingHit(salvo.Carrier ?? target.Id, target.Id, weapon, salvo.Position - salvo.Velocity, missile.ModuleDamage, e));
        }
        salvo.Count = 0;
    }

    private static void Attack(BattleState state, SwarmState swarm, Dictionary<ShipId, ShipState> ships, List<PendingHit> hits, BattleJournal journal)
    {
        var parasite = swarm.Parasite!;
        // Retour : munitions épuisées, cible perdue, ou juste assez d'endurance pour rentrer.
        bool carrierAlive = Alive(ships, swarm.Carrier, out var carrier);
        if (!swarm.Returning && swarm.Target is not null)
        {
            bool targetGone = !Alive(ships, swarm.Target, out _);
            int roundsHome = carrierAlive ? (int)Math.Ceiling((carrier.Position - swarm.Position).Length / parasite.Speed) : 0;
            if (targetGone || swarm.ShotsLeft <= 0 || swarm.RoundsLeft <= roundsHome + 1)
            {
                swarm.Returning = true;
                journal.Add(state.Round, "Vectors", "ParasitesReturning", swarm.Side.Value, swarm.Id.Value, null, swarm.Count);
            }
        }

        if (!swarm.Returning && swarm.ShotsLeft > 0 && Alive(ships, swarm.Target, out var target))
        {
            var table = state.ContactsOf(swarm.Side);
            var level = table.Find(target.Id.Value) is { } c && !c.IsGhost(state.Round) ? c.Level : ContactLevel.Detected;
            var rng = new RngStream(state.Seed, DrawPurpose.Hit, state.Round, 3_000_000 + swarm.Id.Value);
            bool fired = false;
            double distance = (target.Position - swarm.Position).Length;
            foreach (var w in swarm.Weapons)
            {
                if (distance > w.Range) continue;
                for (int unit = 0; unit < swarm.Count * w.ShotsPerRound; unit++)
                {
                    double attenuation = w.Family == WeaponFamily.Cannon ? 1 - w.Falloff * distance / w.Range : 1;
                    double p = Math.Clamp(w.Accuracy * attenuation * Fire.SizeFactor(target) * (1 - Fire.Evasion(target)) * Fire.ContactFactor(level),
                        Fire.MinChance, Fire.MaxChance);
                    bool hit = rng.Chance(p);
                    var e = journal.Add(state.Round, "Vectors", hit ? "ParasiteHit" : "ParasiteMiss", swarm.Side.Value, target.Id.Value, null, swarm.Id.Value, p);
                    if (hit) hits.Add(new PendingHit(swarm.Carrier ?? target.Id, target.Id, w, swarm.Position, Fire.ModuleDamageAt(w, distance), e));
                    fired = true;
                }
            }
            if (fired) swarm.ShotsLeft--;
        }

        // Appontage : au contact du porteur, l'essaim rentre en baie et se réarme.
        if ((swarm.Returning || swarm.Target is null) && carrierAlive && (carrier.Position - swarm.Position).Length <= parasite.Speed
            && (swarm.Returning || swarm.RoundsLeft <= 1))
        {
            var entry = carrier.Hangar.FirstOrDefault(h => h.Def.Id == parasite.Id);
            if (entry is not null)
            {
                for (int i = 0; i < swarm.Count; i++) entry.Rearming.Add(parasite.RearmRounds);
                journal.Add(state.Round, "Vectors", "ParasitesDocked", swarm.Side.Value, swarm.Id.Value, null, swarm.Count);
                swarm.Count = 0;
                return;
            }
        }
        if (swarm.Target is null && !swarm.Returning && swarm.RoundsLeft <= 1) swarm.Returning = true;
        if (swarm.RoundsLeft <= 0)
        {
            journal.Add(state.Round, "Vectors", "ParasitesLost", swarm.Side.Value, swarm.Id.Value, null, swarm.Count);
            swarm.Count = 0;
        }
    }

    /// <summary>Un missile frappe comme une arme : mêmes règles de bouclier et d'armure.</summary>
    public static WeaponDef AsWeapon(MissileDef m) =>
        new(m.Id, WeaponFamily.Launcher, m.ModuleDamage, m.ShieldDamage, m.Penetration, m.Speed * m.EnduranceRounds,
            m.Accuracy, 0, 0, 1, 0, false);
}
