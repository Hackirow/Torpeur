namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;
using SpaceOpera.Core.Random;

/// <summary>Coup au but en attente de résolution : tous les tirs de l'impulse partent avant les dégâts.</summary>
/// <summary>Coup au but en attente de la phase des dégâts. <paramref name="BySide"/> : camp tireur, pour les pertes par paire (n° 1832).</summary>
public sealed record PendingHit(ShipId Shooter, ShipId Target, WeaponDef Weapon, Hex From, int HullDestruction, EventId Cause, SideId? BySide = null);

/// <summary>
/// Phase 5 : tirs directs (canons et rayons). Une arme tire sur une piste de la table de contacts de son camp,
/// dans l'arc de son montage (n° 291) et à portée. Probabilité de toucher (n° 902, remplace le n° 289) :
/// base (précision de l'arme) × portée × piste × esquive × compétence, de 0 à 100 %, sans autres bornes (n° 898).
/// Portée : 1 − distance ÷ (2 × portée) pour un canon, 1 pour un rayon (n° 923). Piste : détectée × 0,5, classée × 1,
/// identifiée × 1,5 (n° 897), un cran de moins si la cible brouille (n° 901). Esquive : 1 − vitesse transverse ÷ vitesse
/// de l'obus, la portée par impulse (n° 900, 887) ; le rayon n'est pas esquivé. Compétence : solution de tir de l'officier,
/// un move par cible engagée (n° 905, 908), puis malus du vaisseau et de l'escadre (n° 648). Plus de facteur de taille
/// ni de bonus de senseur (n° 899, 904). Immanquable : cible immobile et identifiée (n° 903).
/// Les parasites et les missiles gardent l'ancienne formule (<see cref="SizeFactor"/>, <see cref="Evasion"/>)
/// jusqu'à la révision du lanceur et des parasites.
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
    public static Sector ArcOf(ComponentState weapon) => weapon.Mount switch
    {
        Mount.Chase => Sector.Bow,
        Mount.Retreat => Sector.Stern,
        _ => weapon.Sector,
    };

    /// <summary>
    /// Arc de tir en faces d'hexagone (n° 1405) : chaque arme porte sa taille d'arc, dans l'axe et sur un flanc ; sans
    /// valeur, celle de sa famille (canon et rayon 1 face dans l'axe, 2 sur un flanc ; lanceur 3). Une cible sur la
    /// limite de l'arc est dedans.
    /// </summary>
    public static bool InArc(ShipState shooter, ComponentState weapon, Hex target)
    {
        var size = weapon.Def.EffectsOf<WeaponMount>().FirstOrDefault()?.Arc ?? ArcSizes.Of(weapon.Weapon!.Family);
        return HexArcs.Covers(shooter.Hex, HexArcs.CoveredFaces(shooter.Facing, weapon.Sector, weapon.Mount, shooter.Design.IsStation, size), target);
    }


    /// <summary>Facteur de piste au tir (n° 897) : détectée 0,5, classée 1, identifiée 1,5.</summary>
    public static double TrackFactor(ContactLevel level) => level switch
    {
        ContactLevel.Identified => 1.5,
        ContactLevel.Classified => 1.0,
        ContactLevel.Detected => 0.5,
        _ => 0,
    };

    /// <summary>
    /// Piste vue par le tireur : un cran de moins si la cible a un brouilleur servi (n° 901). Une piste détectée reste
    /// détectée (Retenu CODE) : le brouilleur gêne le tir, il n'efface pas le contact (n° 370).
    /// </summary>
    public static ContactLevel FiringTrack(ContactLevel level, ShipState target) =>
        level > ContactLevel.Detected && Detection.JammerCount(target) > 0 ? level - 1 : level;

    /// <summary>Facteur de portée (n° 898, 923) : 1 − distance ÷ (2 × portée) pour un canon (chute de l'arme), 1 pour un rayon.</summary>
    public static double RangeFactor(WeaponDef w, double distance) =>
        w.Family == WeaponFamily.Cannon ? Math.Max(0, 1 - w.Falloff * distance / w.Range) : 1;

    /// <summary>
    /// Facteur d'esquive (n° 900) : 1 − vitesse transverse de la cible ÷ vitesse de l'obus, borné à 0. La vitesse de l'obus
    /// est la portée du canon par impulse (n° 887). Vitesse transverse = composante de la vitesse relative (cible − tireur)
    /// perpendiculaire à la ligne de visée (Retenu CODE) ; la vitesse relative est la différence des deux vecteurs hexagonaux
    /// (n° 1361), mesurée en largeurs d'hexagone. Au contact, dans le même hexagone, pas d'esquive. Le rayon, quasi instantané, n'est pas esquivé.
    /// </summary>
    public static double DodgeFactor(WeaponDef w, ShipState shooter, ShipState target)
    {
        if (w.Family != WeaponFamily.Cannon || w.Range <= 0) return 1;
        var line = (target.Hex - shooter.Hex).ToPlane();
        double length = line.Length;
        if (length <= 0) return 1;
        var relative = (target.Speed - shooter.Speed).ToPlane();
        double transverse = Math.Abs(line.X * relative.Y - line.Y * relative.X) / length;
        return Math.Max(0, 1 - transverse / w.Range);
    }

    /// <summary>Tir immanquable (n° 903) : cible immobile et identifiée (après brouillage).</summary>
    public static bool Unmissable(ShipState target, ContactLevel firingTrack) =>
        firingTrack == ContactLevel.Identified && target.Speed == Hex.Zero;

    /// <param name="solutionPercent">Solution de tir de l'officier pour cette cible : 125, 100 ou 75 (n° 908).</param>
    public static double HitChance(ShipState shooter, ComponentState weapon, ShipState target, ContactLevel level,
        int squadronPenaltyPercent = 0, int solutionPercent = 100)
    {
        var w = weapon.Weapon!;
        var track = FiringTrack(level, target);
        if (Unmissable(target, track)) return 1;
        int distance = shooter.Hex.DistanceTo(target.Hex);
        // Malus du vaisseau et malus d'escadre s'ajoutent et retirent leur pourcentage (n° 648, 908).
        double commandPenalty = Math.Min(100, CommandPenalty.PercentOf(shooter) + squadronPenaltyPercent) / 100.0;
        double skill = solutionPercent / 100.0 * (1 - commandPenalty);
        double p = w.Accuracy * RangeFactor(w, distance) * TrackFactor(track) * DodgeFactor(w, shooter, target) * skill;
        return Math.Clamp(p, 0, 1);
    }

    /// <summary>
    /// Move de tir de l'officier de tir (n° 905, 906, 908), joué une fois par cible engagée et gardé tant que la bataille
    /// dure : réussite × 5/4, compromis × 1, échec × 3/4. Faute de personnage à bord, l'officier est neutre
    /// (Perception 50, Artillerie 50, difficulté 100, soit un jet à 50 %) : Retenu CODE. L'expérience de l'équipage
    /// donne le contexte (n° 1620, 1631) ; le journal garde le contexte total en dernière valeur.
    /// </summary>
    public static int FireSolution(BattleState state, ShipState shooter, ShipState target, BattleJournal journal)
    {
        if (shooter.FireSolutions.TryGetValue(target.Id.Value, out int known)) return known;
        var check = new MoveCheck(FireMoveId, FireOfficerPerception, FireOfficerArtillery, FireDifficulty, [.. CrewExperience.Modifiers(shooter.Experience)]);
        var result = Moves.Roll(check, state.Seed, state.Impulse, 2_000_000 + shooter.Id.Value * 1000 + target.Id.Value);
        int percent = result.Outcome switch { MoveOutcome.Success => 125, MoveOutcome.Failure => 75, _ => 100 };
        shooter.FireSolutions[target.Id.Value] = percent;
        journal.Add(state.Impulse, "Fire", "FireSolution", shooter.Id.Value, target.Id.Value, null,
            result.Roll, check.Target, (int)result.Outcome, result.Critical ? 1 : 0, percent, check.ContextTotal);
        return percent;
    }

    public const string FireMoveId = "fire.solution";
    public const int FireOfficerPerception = 50, FireOfficerArtillery = 50, FireDifficulty = 100;

    /// <summary>
    /// Tirs gardés pour l'interception : part de la doctrine en centièmes de tir, reste reporté a l'impulse suivant
    /// (Retenu CODE, n° 720), pour que 50 % de 3 tirs donnent 1 puis 2 tirs, et non 2 à chaque impulse.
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
            var rng = new RngStream(state.Seed, DrawPurpose.Hit, state.Impulse, shooter.Id.Value);
            bool fired = false;
            for (int index = 0; index < shooter.Components.Length; index++)
            {
                var weapon = shooter.Components[index];
                weapon.ReservedShots = 0;
                if (weapon.Weapon is not { IsDirect: true } w || !weapon.Powered || !weapon.Functional || weapon.Cooldown > 0) continue;
                if (w.IsCharged)
                {
                    if (FireCharged(state, shooter, index, table, byId, ref rng, journal) is { } rayHit) hits.Add(rayHit);
                    continue;
                }

                int shots = (w.ShotsPerImpulse * weapon.EfficiencyPercent + 99) / 100;
                if (w.CanIntercept)
                {
                    // La doctrine garde une part des tirs contre salves et essaims. Le reste fractionnaire est reporté
                    // a l'impulse suivant (Retenu CODE) : 50 % de 3 tirs réserve en moyenne 1,5 tir, et non 2.
                    (weapon.ReservedShots, weapon.InterceptCarry) = Reserve(shots, shooter.InterceptReservePercent, weapon.InterceptCarry);
                    shots -= weapon.ReservedShots;
                }

                // Petit canon (TST-P3, comme le petit rayon du n° 1703) : tant qu'une salve ou un essaim est à portée et
                // dans l'arc, tous ses tirs vont à l'interception (phase des vecteurs) ; sinon il tire sur les vaisseaux.
                if (w.IsAntiThreat && shots > 0
                    && Vectors.Nearest(state, shooter.Side, shooter.Hex, w.Range, h => InArc(shooter, weapon, h)) is { } threat)
                {
                    weapon.ReservedShots += shots;
                    journal.Add(state.Impulse, "Fire", "ThreatPriority", shooter.Id.Value, threat.Id.Value, null, index, shots);
                    continue;
                }

                var target = ChooseTarget(state, shooter, weapon, table, byId);
                if (target is null) continue;
                var (designated, designatedContact) = target.Value;

                for (int shot = 0; shot < shots; shot++)
                {
                    if (w.AmmoPerShot > 0 && !TakeAmmo(shooter, w.AmmoPerShot))
                    {
                        journal.Add(state.Impulse, "Fire", "OutOfAmmo", shooter.Id.Value, designated.Id.Value, null, index);
                        break;
                    }
                    // Cible dans un stack (n° 1412) : chaque coup peut aller à un autre vaisseau du stack.
                    var (ship, contact) = Stacks.DrawTarget(state, shooter, designated, designatedContact, table, index * 64 + shot, journal);
                    fired = true;
                    int solution = FireSolution(state, shooter, ship, journal);
                    double p = HitChance(shooter, weapon, ship, contact.Level, SquadronCommand.PenaltyPercent(state, shooter), solution);
                    bool hit = rng.Chance(p);
                    var shotId = journal.Add(state.Impulse, "Fire", hit ? "Hit" : "Miss", shooter.Id.Value, ship.Id.Value, null, index, p);
                    state.Relations.FireReceived(state.Impulse, shooter.Side, ship.Side, shotId, journal);
                    if (hit)
                    {
                        hits.Add(new PendingHit(shooter.Id, ship.Id, w, shooter.Hex, HullDestructionAt(w, shooter.Hex.DistanceTo(ship.Hex)), shotId));
                    }
                }
                if (w.ImpulsesBetweenSalvos > 0) weapon.Cooldown = w.ImpulsesBetweenSalvos;
                if (fired) shooter.FireNoise += Detection.FireNoise(w.Family);
            }
            // Une arme ne consomme son énergie que si elle tire ; un rayon à charge la consomme en chargeant (Upkeep).
            if (fired)
                shooter.EnergySpent += shooter.Components.Where(m => m.Powered && m.Weapon is { IsDirect: true, IsCharged: false }).Sum(m => m.Def.EnergyDemand);
        }
        return hits;
    }

    /// <summary>
    /// Tir d'un rayon à charge (n° 922, 928-930) : une cible par impulse, quand la charge atteint le rythme de la doctrine.
    /// Il vide toute sa charge, touché ou non ; dégâts = valeurs par unité × charge × atténuation (1 − distance ÷ 2 portée,
    /// soit la moitié à 60 cases pour une portée de 60) ; l'éclair ajoute la charge déchargée au bruit de l'impulse (n° 930).
    /// </summary>
    private static PendingHit? FireCharged(BattleState state, ShipState shooter, int index, ContactTable table,
        Dictionary<int, ShipState> byId, ref RngStream rng, BattleJournal journal)
    {
        var weapon = shooter.Components[index];
        var w = weapon.Weapon!;
        int threshold = Math.Max(1, (w.Charge!.Accumulation * shooter.RayFirePercent + 99) / 100);
        if (weapon.Charge < threshold) return null;
        // Petit rayon (n° 779, 782, 1703) : d'abord la salve ou l'essaim le plus proche dans l'arc et à portée.
        if (w.IsAntiThreat
            && Vectors.Nearest(state, shooter.Side, shooter.Hex, w.Range, h => InArc(shooter, weapon, h)) is { } prey)
        {
            int load = weapon.Charge;
            weapon.Charge = 0;
            shooter.FireNoise += load;
            int distance = shooter.Hex.DistanceTo(prey.Hex);
            double chance = Math.Clamp(w.Accuracy * (1 - prey.Evasion), MinChance, MaxChance);
            if (rng.Chance(chance))
            {
                int killed = prey.TakeHits(Discharge(w, load, distance).HullDestruction);
                journal.Add(state.Impulse, "Vectors", "Intercepted", shooter.Id.Value, prey.Id.Value, null, killed, prey.Count);
            }
            return null;
        }
        var target = ChooseTarget(state, shooter, weapon, table, byId);
        if (target is null) return null;
        var (ship, contact) = Stacks.DrawTarget(state, shooter, target.Value.Ship, target.Value.Contact, table, index * 64, journal);
        int charge = weapon.Charge;
        weapon.Charge = 0;
        shooter.FireNoise += charge;
        int solution = FireSolution(state, shooter, ship, journal);
        double p = HitChance(shooter, weapon, ship, contact.Level, SquadronCommand.PenaltyPercent(state, shooter), solution);
        bool hit = rng.Chance(p);
        var shotId = journal.Add(state.Impulse, "Fire", hit ? "Hit" : "Miss", shooter.Id.Value, ship.Id.Value, null, index, p, charge);
        state.Relations.FireReceived(state.Impulse, shooter.Side, ship.Side, shotId, journal);
        if (!hit) return null;
        var discharge = Discharge(w, charge, shooter.Hex.DistanceTo(ship.Hex));
        return new PendingHit(shooter.Id, ship.Id, discharge, shooter.Hex, discharge.HullDestruction, shotId);
    }

    /// <summary>Arme équivalente à une décharge : valeurs par unité × charge × atténuation, arrondies au plus proche (n° 928).</summary>
    public static WeaponDef Discharge(WeaponDef w, int charge, double distance)
    {
        double k = charge * Math.Max(0, 1 - w.Falloff * distance / w.Range);
        int V(int perUnit) => (int)Math.Round(perUnit * k, MidpointRounding.AwayFromZero);
        return w with { ShieldDisruption = V(w.ShieldDisruption), Penetration = V(w.Penetration), HullDestruction = V(w.HullDestruction) };
    }

    /// <summary>La piste désignée si elle est valable, sinon la plus proche dans l'arc et à portée.</summary>
    /// <remarks>Seuls comptent les camps que le tireur peut viser : ennemis, ou neutres en feu libre (n° 1826).</remarks>
    internal static (ShipState Ship, Contact Contact)? ChooseTarget(
        BattleState state, ShipState shooter, ComponentState weapon, ContactTable table, Dictionary<int, ShipState> byId)
    {
        int impulse = state.Impulse;
        (ShipState, Contact)? best = null;
        int bestDistance = int.MaxValue;
        foreach (var contact in table.Tracks)
        {
            if (contact.IsGhost(impulse) || contact.Level == ContactLevel.None) continue;
            if (!byId.TryGetValue(contact.TrackId, out var ship) || ship.Status != ShipStatus.Active) continue;
            if (!state.Relations.MayFire(shooter.Side, ship.Side)) continue;
            int distance = shooter.Hex.DistanceTo(ship.Hex);
            if (distance > weapon.Weapon!.Range || !InArc(shooter, weapon, ship.Hex)) continue;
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
        var stores = ship.Components.Where(m => m.Functional && m.Def.EffectsOf<Storage>().Any(s => s.Kind == kind)).ToList();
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
