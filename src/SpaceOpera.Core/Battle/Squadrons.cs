namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

/// <summary>
/// Escadre en bataille : mission, posture et manœuvre fixées par l'IA (ou le joueur) par commandes ;
/// part d'interception et priorité énergétique transmises à ses vaisseaux ; rupture quand ses pertes
/// dépassent le risque accepté de sa doctrine.
/// </summary>
public sealed class SquadronState
{
    public required SquadronId Id { get; init; }
    public required SideId Side { get; init; }
    public Mission Mission { get; set; } = Mission.Engage;
    public Posture Posture { get; set; } = Posture.Balanced;
    /// <summary>Émission de l'escadre (n° 752), recopiée sur ses vaisseaux au début de chaque impulse.</summary>
    public Emission Emission { get; set; } = Emission.Normal;
    public Maneuver Maneuver { get; set; } = Maneuver.Close;
    /// <summary>
    /// Distance de combat choisie par l'escadre (n° 777), en unités de carte ; 0 = celle de ses armes de prédilection.
    /// Elle règle la route parallèle et la tenue de distance.
    /// </summary>
    public int EngagementRange { get; set; }
    /// <summary>Piste visée par toute l'escadre (tir concentré).</summary>
    public int? TargetTrack { get; set; }
    public List<Vec2> Waypoints { get; set; } = [];
    public int InterceptSharePercent { get; set; } = Doctrine.Standard.InterceptSharePercent;
    /// <summary>Rythme de tir des rayons à charge (n° 929), tiré de la doctrine.</summary>
    public int RayFirePercent { get; set; } = 100;

    /// <summary>Instant du pivot de la passe en X, en % de la plus longue portée (n° 1618), venu de la doctrine.</summary>
    public int PivotPercent { get; set; } = 50;
    /// <summary>
    /// Figure tactique imposée par le scénario ou le plan (n° 1654) : tenue tant qu'un contact est visé. Sans figure,
    /// la manœuvre suit la posture ; la barre en T choisie par la posture reste une dérive latérale (Retenu CODE).
    /// </summary>
    public Maneuver? Figure { get; set; }
    public int RiskAcceptedPercent { get; set; } = Doctrine.Standard.RiskAcceptedPercent;
    public IReadOnlyList<EnergyUse> EnergyPriority { get; set; } = Doctrine.DefaultEnergyPriority;
    public int PointsCommitted { get; set; }
    public int PointsLost { get; set; }
    /// <summary>Rompue : manœuvre forcée à Disengage vers le point de sortie le plus proche.</summary>
    public bool Broken { get; set; }

    /// <summary>Pertes en % des points engagés (arrondi vers le bas).</summary>
    public int LossPercent => PointsCommitted == 0 ? 0 : 100 * PointsLost / PointsCommitted;

    /// <summary>Commandant (n° 649) : charisme et Escadre pour commander, perception et Astrogation pour émerger.</summary>
    public Commander Commander { get; set; } = new();
    /// <summary>Échelon naval de la formation (n° 694, 695) : escadre par défaut.</summary>
    public Definitions.NavalEchelon Echelon { get; set; } = Definitions.NavalEchelon.Escadre;

    /// <summary>Grade du commandant : celui du scénario, sinon le grade qui commande le rang de la formation (n° 699).</summary>
    public Definitions.MilitaryRank CommanderRank => Commander.Rank ?? Definitions.Ranks.CommandOf(Echelon);
    /// <summary>Points de Cohésion payés par les compromis d'un chef audacieux (n° 646).</summary>
    public int CohesionCost { get; set; }
    /// <summary>Expérience de l'équipage de l'escadre, 0 à 100 (n° 1621) : Rodée par défaut.</summary>
    public int CrewExperience { get; set; } = Battle.CrewExperience.Default;
    /// <summary>
    /// Cohésion d'escadre sur 100 (Retenu CODE) : 100 − (pertes en % des points + coûts des compromis), la chute
    /// étant multipliée selon le rang de l'équipage (n° 1702). Seuils 50/25/5 (n° 562) : ébranlée, repli, débandade.
    /// </summary>
    public int Cohesion => Math.Max(0, 100 - (LossPercent + CohesionCost) * Battle.CrewExperience.CohesionDropPercent(CrewExperience) / 100);
    /// <summary>Le premier jet d'engagement a eu lieu (n° 645).</summary>
    public bool Engaged { get; set; }
    /// <summary>Le jet de passage sous 50 de Cohésion a eu lieu.</summary>
    public bool ShakenRolled { get; set; }
    /// <summary>Pavillon connu au dernier entretien : sa perte donne un jet de succession.</summary>
    public ShipId? Flagship { get; set; }
    public int LostAtLastRoll { get; set; }
    public int LastRollImpulse { get; set; } = -1;
    public Moves.MoveOutcome? LastOutcome => LastResult?.Outcome;
    /// <summary>Dernier jet de commandement, réutilisé pour un second ordre du même impulse.</summary>
    public Moves.MoveResult? LastResult { get; set; }
    /// <summary>Départage gagné contre les poursuivants : l'escadre peut sortir (n° 651).</summary>
    public bool EscapeGranted { get; set; }
    /// <summary>Après un départage perdu, impulse à partir duquel l'escadre peut retenter de sortir.</summary>
    public int NextContestImpulse { get; set; }
    /// <summary>Impulse où l'escadre n'a pas l'initiative (compromis d'un chef prudent).</summary>
    public int InitiativeLostImpulse { get; set; } = -1;
    /// <summary>Ordres retardés par un échec : ils passent a l'impulse suivant sans nouveau jet.</summary>
    public List<ISquadronCommand> Delayed { get; set; } = [];

    /// <summary>Malus de dépassement de commandement de l'impulse (n° 148), fixé au début de la phase 1.</summary>
    public int OverflowPercent { get; set; }

    /// <summary>Capacité de chaque rang de parasites, tirée de la doctrine (n° 710).</summary>
    public ParasiteEchelons ParasiteEchelons { get; set; } = ParasiteEchelons.Default;

    public void ApplyDoctrine(Doctrine doctrine)
    {
        ParasiteEchelons = doctrine.ParasiteEchelons ?? ParasiteEchelons.Default;
        InterceptSharePercent = doctrine.InterceptSharePercent;
        RayFirePercent = doctrine.RayFirePercent;
        PivotPercent = doctrine.PivotPercent;
        RiskAcceptedPercent = doctrine.RiskAcceptedPercent;
        EnergyPriority = doctrine.EnergyPriority;
        Posture = doctrine.Posture;
    }

    public SquadronState Clone()
    {
        var copy = (SquadronState)MemberwiseClone();
        copy.Waypoints = [.. Waypoints];
        copy.Delayed = [.. Delayed];
        return copy;
    }
}

public static class Squadrons
{
    /// <summary>
    /// Recopie la doctrine de chaque escadre sur ses vaisseaux et fixe son malus de dépassement de commandement
    /// pour l'impulse (début de la phase 1).
    /// </summary>
    public static void PushDoctrine(BattleState state, IReadOnlyList<ShipState> ships)
    {
        foreach (var sq in state.Squadrons)
            sq.OverflowPercent = FormationCommand.OverflowPercent(state, sq);
        foreach (var ship in ships)
            if (state.SquadronOf(ship) is { } sq)
            {
                ship.InterceptReservePercent = sq.InterceptSharePercent;
                ship.RayFirePercent = sq.RayFirePercent;
                ship.EnergyPriority = sq.EnergyPriority;
                ship.Emission = sq.Emission;
            }
    }

    /// <summary>
    /// Entretien : pertes en points (vaisseaux détruits ou épaves), Cohésion et jets de commandement hors ordres
    /// (passage sous 50, succession au pavillon, n° 645). Rupture quand les pertes dépassent strictement le risque
    /// accepté, ou repli sous 25 et débandade sous 5 de Cohésion, automatiques (n° 646). Une escadre rompue passe
    /// en Disengage, sans commande à part. Un échec hors ordre fait perdre l'initiative a l'impulse suivant (Retenu CODE).
    /// </summary>
    public static void UpdateLosses(BattleState state, BattleJournal journal)
    {
        foreach (var sq in state.Squadrons.OrderBy(s => s.Id.Value))
        {
            var ships = state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side).ToList();
            sq.PointsCommitted = ships.Sum(s => s.Points);
            // Pertes en valeur (Retenu CODE, n° 720) : les dégâts comptent au prorata des cases détruites, pour qu'une
            // escadre d'un seul vaisseau puisse rompre avant sa destruction.
            sq.PointsLost = ships.Sum(s => s.LostPoints);
            if (!ships.Any(s => s.Status == ShipStatus.Active)) continue;

            var flagship = SquadronCommand.Flagship(state, sq);
            bool succession = sq.Flagship is { } old && flagship is not null && flagship.Id != old;
            sq.Flagship = flagship?.Id;
            if (succession) RollOutsideOrder(state, sq, "succession", journal);
            if (!sq.ShakenRolled && sq.Cohesion < CohesionThresholds.Shaken)
            {
                sq.ShakenRolled = true;
                RollOutsideOrder(state, sq, "shaken", journal);
            }

            if (sq.Broken) continue;
            bool overRisk = sq.LossPercent > sq.RiskAcceptedPercent;
            bool withdraw = sq.Cohesion < CohesionThresholds.Withdraw;
            if (!overRisk && !withdraw) continue;
            sq.Broken = true;
            sq.Maneuver = Maneuver.Disengage;
            sq.Delayed.Clear();
            string type = sq.Cohesion < CohesionThresholds.Rout ? "SquadronRouted" : "SquadronBroken";
            journal.Add(state.Impulse, "Upkeep", type, sq.Id.Value, -1, null, sq.LossPercent, sq.RiskAcceptedPercent, sq.Cohesion);
        }
    }

    private static void RollOutsideOrder(BattleState state, SquadronState sq, string reason, BattleJournal journal)
    {
        var outcome = SquadronCommand.Roll(state, sq, reason, engagement: false, initiativeImpulse: state.Impulse + 1, journal);
        if (outcome == Moves.MoveOutcome.Failure) sq.InitiativeLostImpulse = state.Impulse + 1;
    }

    /// <summary>
    /// Sortie (n° 122) : un vaisseau dont l'escadre est en Disengage et qui atteint un point de sortie quitte le combat.
    /// Un vaisseau détaché (n° 765) sort de même, seul et sans départage de poursuite (Retenu IA).
    /// </summary>
    public static void CheckExits(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        if (state.ExitPoints.Count == 0) return;
        var blocked = new HashSet<SquadronId>();
        foreach (var ship in ships)
        {
            if (ship.Status != ShipStatus.Active) continue;
            bool atExit = state.ExitPoints.Any(p => (p - ship.Position).Length <= state.ExitRadius);
            if (ship.Detached && atExit)
            {
                ship.Status = ShipStatus.Escaped;
                journal.Add(state.Impulse, "Movement", "ShipEscaped", ship.Id.Value, -1, null, ship.Position.X, ship.Position.Y);
                continue;
            }
            if (state.SquadronOf(ship) is not { Maneuver: Maneuver.Disengage } sq) continue;
            if (!atExit) continue;
            if (blocked.Contains(sq.Id) || !Pursuit.MayEscape(state, sq, journal)) { blocked.Add(sq.Id); continue; }
            ship.Status = ShipStatus.Escaped;
            journal.Add(state.Impulse, "Movement", "ShipEscaped", ship.Id.Value, -1, null, ship.Position.X, ship.Position.Y);
        }
    }
}

/// <summary>
/// Charge de commandement d'une formation (n° 147, 148, 153, 156, 714). Chaque vaisseau ou station en ligne pèse son
/// coût en points (parasite 1, escorteur 4, croiseur 8, batailleur 16) ; correctement commandé, c'est-à-dire avec son
/// capitaine au grade requis (n° 699, toujours vrai en tranche 1) et sans dépassement au pont, il n'en pèse que la
/// moitié (délégation, n° 153). La charge se compare à la capacité du grade du chef (commodore 16, n° 714) ; chaque
/// tranche de 4 points au-delà coûte 5 % de précision à toute la formation, plafonné à 35 % (n° 148).
/// Les parasites restent à la charge de leur chef d'escadrille (n° 158) et ne comptent pas ici.
/// </summary>
public static class FormationCommand
{
    public const int PerStep = 5, StepSize = 4, Cap = 35;

    public static int ShipLoad(ShipState ship)
    {
        int cost = Ranks.CommandCost(ship.Design);
        return CommandPenalty.PercentOf(ship) == 0 ? cost / 2 : cost;
    }

    public static int Load(BattleState state, SquadronState sq) =>
        state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side && s.Status == ShipStatus.Active).Sum(ShipLoad);

    public static int Capacity(SquadronState sq) => Ranks.CommandCapacity(sq.CommanderRank);

    public static int Excess(BattleState state, SquadronState sq) => Math.Max(0, Load(state, sq) - Capacity(sq));

    /// <summary>Tranches de 4 points au-delà de la capacité, arrondies au-dessus.</summary>
    public static int Bands(BattleState state, SquadronState sq) => (Excess(state, sq) + StepSize - 1) / StepSize;

    public static int OverflowPercent(BattleState state, SquadronState sq) => Math.Min(Cap, PerStep * Bands(state, sq));
}

/// <summary>
/// Malus de commandement, en % entier : 5 % par tranche de 4 membres d'équipage au-delà de la capacité des ponts
/// vivants (arrondi au-dessus), plafonné à 35 %. Recalculé à chaque usage, donc sur les pertes.
/// </summary>
public static class CommandPenalty
{
    public const int PerStep = 5, StepSize = 4, Cap = 35;

    public static int CrewCapacity(ShipState ship) =>
        ship.Components.Where(m => m.Functional).Sum(m => m.Def.EffectsOf<Command>().Sum(c => c.CrewCapacity) * m.EfficiencyPercent / 100);

    public static int CrewAboard(ShipState ship) => ship.Components.Sum(m => m.CrewPresent);

    public static int PercentOf(ShipState ship)
    {
        if (ship.Components.Length == 0) return 0;
        int excess = CrewAboard(ship) - CrewCapacity(ship);
        if (excess <= 0) return 0;
        return Math.Min(Cap, PerStep * ((excess + StepSize - 1) / StepSize));
    }
}

/// <summary>
/// Désengager contre Poursuivre (n° 642, 651) : quand une escadre en Disengage atteint un point de sortie alors
/// qu'une escadre adverse en mission de poursuite vise l'un de ses vaisseaux, chaque commandant fait son jet de
/// commandement et la meilleure issue l'emporte (puis la plus grande marge ; à égalité, celui qui se désengage).
/// Gagné : l'escadre sort. Perdu : elle est retenue et ne peut retenter qu'après 3 impulses (Retenu CODE).
/// </summary>
public static class Pursuit
{
    public const int RetryImpulses = 3;

    public static IEnumerable<SquadronState> PursuersOf(BattleState state, SquadronState sq)
    {
        var ownShips = state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side).Select(s => s.Id.Value).ToHashSet();
        return state.Squadrons
            .Where(p => p.Side != sq.Side && p.Mission == Mission.Pursue && !p.Broken && p.TargetTrack is { } t && ownShips.Contains(t))
            .Where(p => state.Ships.Any(s => s.Squadron == p.Id && s.Side == p.Side && s.Status == ShipStatus.Active))
            .OrderBy(p => p.Id.Value);
    }

    public static bool MayEscape(BattleState state, SquadronState sq, BattleJournal journal)
    {
        if (sq.EscapeGranted) return true;
        var pursuers = PursuersOf(state, sq).ToList();
        if (pursuers.Count == 0) return true;
        if (state.Impulse < sq.NextContestImpulse) return false;

        var mine = SquadronCommand.RollResult(state, sq, "contest", false, state.Impulse + 1, journal);
        var best = pursuers.Select(p => SquadronCommand.RollResult(state, p, "contest", false, state.Impulse + 1, journal))
            .OrderByDescending(r => r.Outcome).ThenByDescending(r => r.Margin).First();
        bool escapes = mine.Outcome > best.Outcome || (mine.Outcome == best.Outcome && mine.Margin >= best.Margin);
        journal.Add(state.Impulse, "Movement", "PursuitContest", sq.Id.Value, pursuers[0].Id.Value, null,
            (int)mine.Outcome, mine.Margin, (int)best.Outcome, best.Margin, escapes ? 1 : 0);
        if (escapes) sq.EscapeGranted = true;
        else sq.NextContestImpulse = state.Impulse + RetryImpulses;
        return escapes;
    }
}

