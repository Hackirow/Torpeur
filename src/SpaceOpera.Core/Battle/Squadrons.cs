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
    public Maneuver Maneuver { get; set; } = Maneuver.Close;
    /// <summary>Piste visée par toute l'escadre (tir concentré).</summary>
    public int? TargetTrack { get; set; }
    public List<Vec2> Waypoints { get; set; } = [];
    public int InterceptSharePercent { get; set; } = Doctrine.Standard.InterceptSharePercent;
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
    /// <summary>
    /// Cohésion d'escadre sur 100 (Retenu CODE) : 100 − pertes en % des points − coûts des compromis.
    /// Seuils 50/25/5 (n° 562) : ébranlée, repli, débandade.
    /// </summary>
    public int Cohesion => Math.Max(0, 100 - LossPercent - CohesionCost);
    /// <summary>Le premier jet d'engagement a eu lieu (n° 645).</summary>
    public bool Engaged { get; set; }
    /// <summary>Le jet de passage sous 50 de Cohésion a eu lieu.</summary>
    public bool ShakenRolled { get; set; }
    /// <summary>Pavillon connu au dernier entretien : sa perte donne un jet de succession.</summary>
    public ShipId? Flagship { get; set; }
    public int LostAtLastRoll { get; set; }
    public int LastRollRound { get; set; } = -1;
    public Moves.MoveOutcome? LastOutcome => LastResult?.Outcome;
    /// <summary>Dernier jet de commandement, réutilisé pour un second ordre du même round.</summary>
    public Moves.MoveResult? LastResult { get; set; }
    /// <summary>Départage gagné contre les poursuivants : l'escadre peut sortir (n° 651).</summary>
    public bool EscapeGranted { get; set; }
    /// <summary>Après un départage perdu, round à partir duquel l'escadre peut retenter de sortir.</summary>
    public int NextContestRound { get; set; }
    /// <summary>Round où l'escadre n'a pas l'initiative (compromis d'un chef prudent).</summary>
    public int InitiativeLostRound { get; set; } = -1;
    /// <summary>Ordres retardés par un échec : ils passent au round suivant sans nouveau jet.</summary>
    public List<ISquadronCommand> Delayed { get; set; } = [];

    /// <summary>Capacité de chaque rang de parasites, tirée de la doctrine (n° 710).</summary>
    public ParasiteEchelons ParasiteEchelons { get; set; } = ParasiteEchelons.Default;

    public void ApplyDoctrine(Doctrine doctrine)
    {
        ParasiteEchelons = doctrine.ParasiteEchelons ?? ParasiteEchelons.Default;
        InterceptSharePercent = doctrine.InterceptSharePercent;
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
    /// <summary>Recopie la doctrine de chaque escadre sur ses vaisseaux (début de la phase 1).</summary>
    public static void PushDoctrine(BattleState state, IReadOnlyList<ShipState> ships)
    {
        foreach (var ship in ships)
            if (state.SquadronOf(ship) is { } sq)
            {
                ship.InterceptReservePercent = sq.InterceptSharePercent;
                ship.EnergyPriority = sq.EnergyPriority;
            }
    }

    /// <summary>
    /// Entretien : pertes en points (vaisseaux détruits ou épaves), Cohésion et jets de commandement hors ordres
    /// (passage sous 50, succession au pavillon, n° 645). Rupture quand les pertes dépassent strictement le risque
    /// accepté, ou repli sous 25 et débandade sous 5 de Cohésion, automatiques (n° 646). Une escadre rompue passe
    /// en Disengage, sans commande à part. Un échec hors ordre fait perdre l'initiative au round suivant (Retenu CODE).
    /// </summary>
    public static void UpdateLosses(BattleState state, BattleJournal journal)
    {
        foreach (var sq in state.Squadrons.OrderBy(s => s.Id.Value))
        {
            var ships = state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side).ToList();
            sq.PointsCommitted = ships.Sum(s => s.Points);
            sq.PointsLost = ships.Where(s => s.Status is ShipStatus.Destroyed or ShipStatus.Wreck).Sum(s => s.Points);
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
            journal.Add(state.Round, "Upkeep", type, sq.Id.Value, -1, null, sq.LossPercent, sq.RiskAcceptedPercent, sq.Cohesion);
        }
    }

    private static void RollOutsideOrder(BattleState state, SquadronState sq, string reason, BattleJournal journal)
    {
        var outcome = SquadronCommand.Roll(state, sq, reason, engagement: false, initiativeRound: state.Round + 1, journal);
        if (outcome == Moves.MoveOutcome.Failure) sq.InitiativeLostRound = state.Round + 1;
    }

    /// <summary>
    /// Sortie (n° 122) : un vaisseau dont l'escadre est en Disengage et qui atteint un point de sortie quitte le combat.
    /// </summary>
    public static void CheckExits(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        if (state.ExitPoints.Count == 0) return;
        var blocked = new HashSet<SquadronId>();
        foreach (var ship in ships)
        {
            if (ship.Status != ShipStatus.Active || state.SquadronOf(ship) is not { Maneuver: Maneuver.Disengage } sq) continue;
            if (!state.ExitPoints.Any(p => (p - ship.Position).Length <= state.ExitRadius)) continue;
            if (blocked.Contains(sq.Id) || !Pursuit.MayEscape(state, sq, journal)) { blocked.Add(sq.Id); continue; }
            ship.Status = ShipStatus.Escaped;
            journal.Add(state.Round, "Movement", "ShipEscaped", ship.Id.Value, -1, null, ship.Position.X, ship.Position.Y);
        }
    }
}

/// <summary>
/// Malus de commandement, en % entier : 5 % par tranche de 4 membres d'équipage au-delà de la capacité des ponts
/// vivants (arrondi au-dessus), plafonné à 35 %. Recalculé à chaque usage, donc sur les pertes.
/// </summary>
public static class CommandPenalty
{
    public const int PerStep = 5, StepSize = 4, Cap = 35;

    public static int CrewCapacity(ShipState ship) =>
        ship.Modules.Where(m => m.Alive).Sum(m => m.Def.EffectsOf<Command>().Sum(c => c.CrewCapacity) * m.EfficiencyPercent / 100);

    public static int CrewAboard(ShipState ship) => ship.Modules.Sum(m => m.CrewPresent);

    public static int PercentOf(ShipState ship)
    {
        if (ship.Modules.Length == 0) return 0;
        int excess = CrewAboard(ship) - CrewCapacity(ship);
        if (excess <= 0) return 0;
        return Math.Min(Cap, PerStep * ((excess + StepSize - 1) / StepSize));
    }
}

/// <summary>
/// Désengager contre Poursuivre (n° 642, 651) : quand une escadre en Disengage atteint un point de sortie alors
/// qu'une escadre adverse en mission de poursuite vise l'un de ses vaisseaux, chaque commandant fait son jet de
/// commandement et la meilleure issue l'emporte (puis la plus grande marge ; à égalité, celui qui se désengage).
/// Gagné : l'escadre sort. Perdu : elle est retenue et ne peut retenter qu'après 3 rounds (Retenu CODE).
/// </summary>
public static class Pursuit
{
    public const int RetryRounds = 3;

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
        if (state.Round < sq.NextContestRound) return false;

        var mine = SquadronCommand.RollResult(state, sq, "contest", false, state.Round + 1, journal);
        var best = pursuers.Select(p => SquadronCommand.RollResult(state, p, "contest", false, state.Round + 1, journal))
            .OrderByDescending(r => r.Outcome).ThenByDescending(r => r.Margin).First();
        bool escapes = mine.Outcome > best.Outcome || (mine.Outcome == best.Outcome && mine.Margin >= best.Margin);
        journal.Add(state.Round, "Movement", "PursuitContest", sq.Id.Value, pursuers[0].Id.Value, null,
            (int)mine.Outcome, mine.Margin, (int)best.Outcome, best.Margin, escapes ? 1 : 0);
        if (escapes) sq.EscapeGranted = true;
        else sq.NextContestRound = state.Round + RetryRounds;
        return escapes;
    }
}

