namespace SpaceOpera.Core.Plans;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;

/// <summary>Avancement du plan d'une escadre : étape en cours, impulse d'entrée, issue du jet de l'étape.</summary>
public sealed class PlanProgress
{
    public required PlanDef Plan { get; init; }
    /// <summary>Indice de l'étape en cours ; −1 tant que le plan n'a pas commencé.</summary>
    public int Step { get; set; } = -1;
    public int StartImpulse { get; set; }
    /// <summary>Issue du jet « Commander l'escadre » lancé à l'entrée dans l'étape ; réussite sans changement d'ordre.</summary>
    public MoveOutcome? Outcome { get; set; }
    /// <summary>Vaisseaux perdus par l'escadre à l'entrée dans l'étape (condition ShipLost).</summary>
    public int LostAtStart { get; set; }
    public bool Finished { get; set; }
    /// <summary>Notes qui ont fait choisir le plan (n° 735), inscrites au journal à son affectation.</summary>
    public IReadOnlyList<double> Scores { get; init; } = [];
    /// <summary>Dernier événement du plan au journal : cause du suivant.</summary>
    public EventId? LastEvent { get; set; }

    public StepDef? Current => Step >= 0 && Step < Plan.Steps.Count && !Finished ? Plan.Steps[Step] : null;

    public PlanProgress Clone() => (PlanProgress)MemberwiseClone();
}

/// <summary>
/// Exécution des plans par les commandants (n° 452, 463, 464, 729), au début de la phase 1, avant les commandes
/// de l'impulse. Entrer dans une étape émet ses ordres ; un changement d'ordre lance « Commander l'escadre » et l'issue
/// choisit la suite. Abandon par défaut à 30 % de pertes ou sous 25 de Cohésion, 10 points de marge en plus pour
/// un téméraire et en moins pour un prudent. Aucun tirage propre : seul le jet de commandement décide.
/// </summary>
public static class PlanRunner
{
    public const int DefaultAbortLossPercent = 30, DefaultAbortCohesion = 25, TemperamentMargin = 10;
    /// <summary>Distance du barycentre au dernier point de passage pour la condition Arrival (Retenu IA).</summary>
    public const double ArrivalRadius = 15;
    /// <summary>Limite d'étapes optionnelle (n° 466, 741) : 3 étapes, plus 1 par tranche de 5 points d'Escadre.</summary>
    public const int StepLimitBase = 3, StepLimitSkillStep = 5;

    /// <summary>Affecte un plan à une escadre de son camp ; il commence au prochain avancement.</summary>
    public static void Assign(BattleState state, AssignPlan command, BattleJournal journal)
    {
        var sq = state.Squadrons.FirstOrDefault(s => s.Id == command.Squadron);
        if (sq is null || command.Plan.Validate().Any())
        {
            journal.Add(state.Impulse, "Plans", "CommandRejected", -1, command.Squadron.Value, null);
            return;
        }
        var progress = new PlanProgress { Plan = command.Plan, Scores = command.Scores ?? [] };
        state.Plans[sq.Id] = progress;
        progress.LastEvent = journal.Add(state.Impulse, "Plans", "PlanAssigned", sq.Id.Value, sq.Side.Value, null,
            [command.Plan.Steps.Count, .. progress.Scores]);
    }

    /// <summary>Fait avancer chaque plan d'un impulse et rend les ordres des étapes qui commencent.</summary>
    public static List<ISquadronCommand> Advance(BattleState state, BattleJournal journal)
    {
        var orders = new List<ISquadronCommand>();
        foreach (var (id, progress) in state.Plans.OrderBy(kv => kv.Key.Value))
        {
            if (progress.Finished) continue;
            var sq = state.Squadrons.FirstOrDefault(s => s.Id == id);
            if (sq is null || !state.Ships.Any(s => s.Squadron == id && s.Side == sq.Side && s.Status == ShipStatus.Active))
            {
                progress.Finished = true;
                continue;
            }
            if (progress.Step < 0)
            {
                // Plan venu du scénario : son affectation s'inscrit au journal quand il commence.
                progress.LastEvent ??= journal.Add(state.Impulse, "Plans", "PlanAssigned", sq.Id.Value, sq.Side.Value, null,
                    [progress.Plan.Steps.Count, .. progress.Scores]);
                Enter(state, sq, progress, 0, journal, orders);
                continue;
            }
            if (state.Impulse <= progress.StartImpulse) continue;
            progress.Outcome ??= sq.LastRollImpulse == progress.StartImpulse && sq.LastOutcome is { } o ? o : MoveOutcome.Success;
            var step = progress.Current!;

            if (ShouldAbort(state, sq, progress, step))
            {
                int fallback = progress.Plan.IndexOf(step.Fallback);
                progress.LastEvent = journal.Add(state.Impulse, "Plans", "StepAbandoned", sq.Id.Value, sq.Side.Value, progress.LastEvent,
                    progress.Step, sq.LossPercent, sq.Cohesion, fallback);
                if (fallback >= 0) Enter(state, sq, progress, fallback, journal, orders);
                else Finish(state, sq, progress, "PlanAbandoned", journal);
                continue;
            }
            if (step.Pass is not { } pass || !IsMet(state, sq, progress, pass)) continue;

            string? nextId = progress.Outcome == MoveOutcome.Success ? step.OnSuccess : step.OnSetback ?? step.OnSuccess;
            int next = nextId is not null ? progress.Plan.IndexOf(nextId) : progress.Step + 1;
            progress.LastEvent = journal.Add(state.Impulse, "Plans", "StepPassed", sq.Id.Value, sq.Side.Value, progress.LastEvent,
                progress.Step, (int)progress.Outcome, next < progress.Plan.Steps.Count ? next : -1);
            if (next >= progress.Plan.Steps.Count) Finish(state, sq, progress, "PlanCompleted", journal);
            else Enter(state, sq, progress, next, journal, orders);
        }
        return orders;
    }

    private static void Enter(BattleState state, SquadronState sq, PlanProgress progress, int index,
        BattleJournal journal, List<ISquadronCommand> orders)
    {
        if (state.PlanStepLimit && index >= StepLimit(sq))
        {
            Finish(state, sq, progress, "PlanCompleted", journal);
            return;
        }
        var step = progress.Plan.Steps[index];
        progress.Step = index;
        progress.StartImpulse = state.Impulse;
        progress.Outcome = null;
        progress.LostAtStart = SquadronCommand.LostShips(state, sq);
        var mission = MissionOf(step.Brick);
        IReadOnlyList<Vec2> waypoints = step.Brick == StepBrick.Wait || step.Waypoints.Count == 0 && step.Brick == StepBrick.Hold
            ? Centroid(state, sq) is { } here ? [here] : []
            : step.Waypoints;
        orders.Add(new SetMission(sq.Id, mission, waypoints));
        if (step.Posture is { } posture) orders.Add(new SetPosture(sq.Id, posture));
        if (step.Emission is { } emission) orders.Add(new SetEmission(sq.Id, emission));
        progress.LastEvent = journal.Add(state.Impulse, "Plans", "StepStarted", sq.Id.Value, sq.Side.Value, progress.LastEvent,
            index, (int)step.Brick, (int)mission);
    }

    private static void Finish(BattleState state, SquadronState sq, PlanProgress progress, string type, BattleJournal journal)
    {
        progress.Finished = true;
        progress.LastEvent = journal.Add(state.Impulse, "Plans", type, sq.Id.Value, sq.Side.Value, progress.LastEvent, progress.Step);
    }

    /// <summary>Limite d'étapes du commandant quand l'option est active (n° 741).</summary>
    public static int StepLimit(SquadronState sq) => StepLimitBase + sq.Commander.Squadron / StepLimitSkillStep;

    /// <summary>
    /// Brique → mission de l'escadre, Retenu (IA) en attendant que la couche formation suive l'étape (PR IA 2) :
    /// l'écran deviendra un rôle de formation (n° 748).
    /// </summary>
    public static Mission MissionOf(StepBrick brick) => brick switch
    {
        StepBrick.Move => Mission.Patrol,
        StepBrick.Hold or StepBrick.Wait => Mission.Defend,
        StepBrick.Attack => Mission.Engage,
        StepBrick.Escort => Mission.Screen,
        _ => Mission.Scout,
    };

    /// <summary>Seuils d'abandon par défaut selon le tempérament (n° 729) : (pertes en %, Cohésion).</summary>
    public static (int LossPercent, int Cohesion) AbortThresholds(Temperament temperament) => temperament == Temperament.Bold
        ? (DefaultAbortLossPercent + TemperamentMargin, DefaultAbortCohesion - TemperamentMargin)
        : (DefaultAbortLossPercent - TemperamentMargin, DefaultAbortCohesion + TemperamentMargin);

    private static bool ShouldAbort(BattleState state, SquadronState sq, PlanProgress progress, StepDef step)
    {
        if (step.Abort is { } abort) return IsMet(state, sq, progress, abort);
        var (loss, cohesion) = AbortThresholds(sq.Commander.Temperament);
        return sq.LossPercent >= loss || sq.Cohesion < cohesion || WatchedGauge(state, sq, step.Brick) < ReadinessRules.Weak;
    }

    /// <summary>
    /// Jauge que surveille une étape sans condition d'abandon propre (n° 766, Retenu IA) : l'offensive pour attaquer,
    /// la défensive pour tenir ou escorter, la manœuvre pour se déplacer ou chercher ; aucune pour attendre.
    /// </summary>
    public static int WatchedGauge(BattleState state, SquadronState sq, StepBrick brick)
    {
        var gauges = Gauges(state, sq);
        return brick switch
        {
            StepBrick.Attack => gauges.Offense,
            StepBrick.Hold or StepBrick.Escort => gauges.Defense,
            StepBrick.Move or StepBrick.Search => gauges.Maneuver,
            _ => 100,
        };
    }

    /// <summary>Jauges de la formation (n° 764) : tous ses vaisseaux, les perdus comptant pour zéro.</summary>
    public static Readiness Gauges(BattleState state, SquadronState sq) => ReadinessRules.Of(
        [.. state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side)], state.Swarms.Where(w => w.Side == sq.Side));

    /// <summary>
    /// Une condition se lit sur ce que le commandant sait : l'état de sa propre escadre et la table de contacts de
    /// son camp, jamais l'état vrai de l'adversaire (n° 370, 734).
    /// </summary>
    public static bool IsMet(BattleState state, SquadronState sq, PlanProgress progress, PlanCondition condition) => condition.Kind switch
    {
        ConditionKind.Impulse => state.Impulse >= condition.Value,
        ConditionKind.Elapsed => state.Impulse - progress.StartImpulse >= condition.Value,
        // La détection de l'impulse en cours n'a pas encore eu lieu : un contact vu a l'impulse précédent compte.
        ConditionKind.Contact => state.ContactsOf(sq.Side).Tracks
            .Any(c => c.Level != ContactLevel.None && c.LastSeenImpulse > 0 && c.LastSeenImpulse >= state.Impulse - 1),
        ConditionKind.Arrival => progress.Current is { Waypoints.Count: > 0 } step && Centroid(state, sq) is { } c
            && (step.Waypoints[^1] - c).Length <= ArrivalRadius,
        ConditionKind.ShipLost => SquadronCommand.LostShips(state, sq) > progress.LostAtStart,
        ConditionKind.LossPercentAtLeast => sq.LossPercent >= condition.Value,
        ConditionKind.CohesionBelow => sq.Cohesion < condition.Value,
        ConditionKind.StockBelowPercent => StockPercent(state, sq, condition.Stock) < condition.Value,
        ConditionKind.OffenseBelow => Gauges(state, sq).Offense < condition.Value,
        ConditionKind.DefenseBelow => Gauges(state, sq).Defense < condition.Value,
        ConditionKind.ManeuverBelow => Gauges(state, sq).Maneuver < condition.Value,
        _ => false,
    };

    /// <summary>Stock restant en % de la capacité des soutes vivantes de l'escadre pour ce stock ; 100 sans soute.</summary>
    public static int StockPercent(BattleState state, SquadronState sq, StockKind kind)
    {
        var stores = state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side && s.Status == ShipStatus.Active)
            .SelectMany(s => s.Components)
            .Where(m => m.Functional)
            .Select(m => (m, cap: m.Def.EffectsOf<Storage>().Where(e => e.Kind == kind).Sum(e => e.Capacity)))
            .Where(x => x.cap > 0)
            .ToList();
        int capacity = stores.Sum(x => x.cap);
        return capacity == 0 ? 100 : 100 * stores.Sum(x => x.m.Stock) / capacity;
    }

    private static Vec2? Centroid(BattleState state, SquadronState sq)
    {
        var ships = state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side && s.Status == ShipStatus.Active).ToList();
        return ships.Count == 0 ? null : ships.Aggregate(Vec2.Zero, (acc, s) => acc + s.Position) * (1.0 / ships.Count);
    }
}
