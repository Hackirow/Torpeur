namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;

/// <summary>Coup au but en attente de résolution : tous les tirs du round partent avant les dégâts.</summary>
public sealed record PendingHit(ShipId Shooter, ShipId Target, WeaponDef Weapon, Vec2 From, int HullDestruction, EventId Cause);

/// <summary>
/// Phase 5 : tirs directs (canons et rayons). Une arme tire sur une piste de la table de contacts de son camp,
/// dans l'arc de son montage (n° 291) et à portée. Probabilité de toucher (n° 289) :
/// précision × atténuation × taille × (1 + 10 % par senseur) × (1 − malus de commandement) × (1 − esquive) × facteur de contact,
/// bornée entre 5 et 95 %.
/// </summary>
public static class Fire
{
    public const double MinChance = 0.05, MaxChance = 0.95;

    public static double ContactFactor(ContactLevel level) => level switch
    {
        ContactLevel.Identified => 1.0,
        ContactLevel.Classified => 0.8,
        ContactLevel.Detected => 0.5,
        _ => 0,
    };

    /// <summary>Taille de la cible : (volume ÷ 30) puissance 1/3.</summary>
    public static double SizeFactor(ShipState target) => Math.Cbrt(target.Design.Cells / 30.0);

    /// <summary>Esquive : 1 − 0,9 puissance (nombre de brouilleurs servis, pondéré par leur rendement).</summary>
    public static double Evasion(ShipState target) => 1 - Math.Pow(0.9, Detection.JammerCount(target));

    /// <summary>Arc de tir d'un montage : chasse = proue, retraite = poupe, flanc = son secteur.</summary>
    public static Sector ArcOf(ModuleState weapon) => weapon.Mount switch
    {
        Mount.Chase => Sector.Bow,
        Mount.Retreat => Sector.Stern,
        _ => weapon.Sector,
    };

    public static bool InArc(ShipState shooter, ModuleState weapon, Vec2 targetPosition) =>
        Arcs.ExposedSector(shooter.Position, shooter.Heading, shooter.Rolled, targetPosition) == ArcOf(weapon);

    public static double HitChance(ShipState shooter, ModuleState weapon, ShipState target, ContactLevel level, int squadronPenaltyPercent = 0)
    {
        var w = weapon.Weapon!;
        double distance = (target.Position - shooter.Position).Length;
        double attenuation = w.Family == WeaponFamily.Cannon ? 1 - w.Falloff * distance / w.Range : 1;
        double sensors = 1 + 0.1 * Detection.SensorStrength(shooter);
        // Malus du vaisseau et malus d'escadre s'ajoutent (n° 648).
        double commandPenalty = Math.Min(100, CommandPenalty.PercentOf(shooter) + squadronPenaltyPercent) / 100.0;
        double p = w.Accuracy * attenuation * SizeFactor(target) * sensors * (1 - commandPenalty)
                 * (1 - Evasion(target)) * ContactFactor(level);
        return Math.Clamp(p, MinChance, MaxChance);
    }

    /// <summary>
    /// Tirs gardés pour l'interception : part de la doctrine en centièmes de tir, reste reporté au round suivant
    /// (Retenu CODE, n° 720), pour que 50 % de 3 tirs donnent 1 puis 2 tirs, et non 2 à chaque round.
    /// </summary>
    public static (int Reserved, int Carry) Reserve(int shots, int percent, int carry)
    {
        int total = shots * percent + carry;
        int reserved = Math.Min(shots, total / 100);
        return (reserved, total - 100 * reserved);
    }

    /// <summary>Dégâts aux modules d'un coup : les rayons perdent en dégâts avec la distance (arrondi au plus proche).</summary>
    public static int HullDestructionAt(WeaponDef w, double distance) =>
        w.Family == WeaponFamily.Ray
            ? (int)Math.Round(w.HullDestruction * (1 - w.Falloff * distance / w.Range), MidpointRounding.AwayFromZero)
            : w.HullDestruction;

    public static List<PendingHit> Apply(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        var hits = new List<PendingHit>();
        var byId = ships.ToDictionary(s => s.Id.Value);
        foreach (var ship in state.Ships) ship.FireNoise = 0;
        foreach (var shooter in ships)
        {
            var table = state.ContactsOf(shooter.Side);
            var rng = new RngStream(state.Seed, DrawPurpose.Hit, state.Round, shooter.Id.Value);
            bool fired = false;
            for (int index = 0; index < shooter.Modules.Length; index++)
            {
                var weapon = shooter.Modules[index];
                weapon.ReservedShots = 0;
                if (weapon.Weapon is not { IsDirect: true } w || !weapon.Powered || !weapon.Alive || weapon.Cooldown > 0) continue;

                int shots = (w.ShotsPerRound * weapon.EfficiencyPercent + 99) / 100;
                if (w.CanIntercept)
                {
                    // La doctrine garde une part des tirs contre salves et essaims. Le reste fractionnaire est reporté
                    // au round suivant (Retenu CODE) : 50 % de 3 tirs réserve en moyenne 1,5 tir, et non 2.
                    (weapon.ReservedShots, weapon.InterceptCarry) = Reserve(shots, shooter.InterceptReservePercent, weapon.InterceptCarry);
                    shots -= weapon.ReservedShots;
                }

                var target = ChooseTarget(shooter, weapon, table, byId, state.Round);
                if (target is null) continue;
                var (ship, contact) = target.Value;

                for (int shot = 0; shot < shots; shot++)
                {
                    if (w.AmmoPerShot > 0 && !TakeAmmo(shooter, w.AmmoPerShot))
                    {
                        journal.Add(state.Round, "Fire", "OutOfAmmo", shooter.Id.Value, ship.Id.Value, null, index);
                        break;
                    }
                    fired = true;
                    double p = HitChance(shooter, weapon, ship, contact.Level, SquadronCommand.PenaltyPercent(state, shooter));
                    bool hit = rng.Chance(p);
                    var shotId = journal.Add(state.Round, "Fire", hit ? "Hit" : "Miss", shooter.Id.Value, ship.Id.Value, null, index, p);
                    if (hit)
                    {
                        double distance = (ship.Position - shooter.Position).Length;
                        hits.Add(new PendingHit(shooter.Id, ship.Id, w, shooter.Position, HullDestructionAt(w, distance), shotId));
                    }
                }
                if (w.RoundsBetweenSalvos > 0) weapon.Cooldown = w.RoundsBetweenSalvos;
                if (fired) shooter.FireNoise += Detection.FireNoise(w.Family);
            }
            // Une arme ne consomme son énergie que si elle tire.
            if (fired)
                shooter.EnergySpent += shooter.Modules.Where(m => m.Powered && m.Weapon is { IsDirect: true }).Sum(m => m.Def.EnergyDemand);
        }
        return hits;
    }

    /// <summary>La piste désignée si elle est valable, sinon la plus proche dans l'arc et à portée.</summary>
    internal static (ShipState Ship, Contact Contact)? ChooseTarget(
        ShipState shooter, ModuleState weapon, ContactTable table, Dictionary<int, ShipState> byId, int round)
    {
        (ShipState, Contact)? best = null;
        double bestDistance = double.MaxValue;
        foreach (var contact in table.Tracks)
        {
            if (contact.IsGhost(round) || contact.Level == ContactLevel.None) continue;
            if (!byId.TryGetValue(contact.TrackId, out var ship) || ship.Status != ShipStatus.Active) continue;
            double distance = (ship.Position - shooter.Position).Length;
            if (distance > weapon.Weapon!.Range || !InArc(shooter, weapon, ship.Position)) continue;
            if (shooter.TargetTrack == contact.TrackId) return (ship, contact);
            if (distance < bestDistance) { bestDistance = distance; best = (ship, contact); }
        }
        return best;
    }

    private static bool TakeAmmo(ShipState ship, int amount) => TakeStock(ship, StockKind.Ammo, amount);

    /// <summary>Prélève un stock dans les soutes vivantes du vaisseau, soute par soute ; rien si le total manque.</summary>
    public static bool TakeStock(ShipState ship, StockKind kind, int amount)
    {
        if (amount <= 0) return true;
        var stores = ship.Modules.Where(m => m.Alive && m.Def.EffectsOf<Storage>().Any(s => s.Kind == kind)).ToList();
        if (stores.Sum(s => s.Stock) < amount) return false;
        foreach (var store in stores)
        {
            int take = Math.Min(store.Stock, amount);
            store.Stock -= take;
            amount -= take;
            if (amount == 0) break;
        }
        return true;
    }
}
