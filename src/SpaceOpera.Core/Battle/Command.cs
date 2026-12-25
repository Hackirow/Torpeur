namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;
using SpaceOpera.Core.Random;

/// <summary>Penchant du commandant, qui choisit le coût d'un compromis (n° 643, 646) ; fixé par le scénario en tranche 1.</summary>
public enum Temperament { Prudent, Bold }

/// <summary>
/// Commandant d'escadre en tranche 1 (n° 649) : caractéristiques et compétences sur 100, 50 par défaut.
/// Charisme + Escadre pour commander (n° 641, 644), perception + Astrogation pour émerger (n° 651).
/// </summary>
public sealed record Commander(
    int Charisma = 50,
    int Squadron = 50,
    int Perception = 50,
    int Astrogation = 50,
    Temperament Temperament = Temperament.Prudent,
    Definitions.MilitaryRank? Rank = null);

/// <summary>
/// « Commander l'escadre » (n° 644 à 650), lancé depuis le vaisseau pavillon : à l'engagement, à chaque changement
/// d'ordre, quand la Cohésion passe sous 50 et quand un successeur prend le commandement. Pas à chaque impulse.
/// Réussite : l'ordre passe avec l'initiative. Compromis : l'ordre passe, un chef prudent cède l'initiative,
/// un audacieux paie 5 de Cohésion. Échec : l'ordre est retardé d'un impulse.
/// </summary>
public static class SquadronCommand
{
    public const string MoveId = "command.squadron";
    public const int BaseDifficulty = 100, DifficultyPerShip = 10;
    public const int ContextStep = 10, BoldCohesionCost = 5;
    /// <summary>Sans l'initiative, le malus de commandement de l'escadre augmente de 10 points cet impulse (Retenu CODE).</summary>
    public const int InitiativeLossPenalty = 10;

    /// <summary>Vaisseau pavillon : le premier vaisseau en ligne de l'escadre (Retenu CODE, en attendant le n° 556).</summary>
    public static ShipState? Flagship(BattleState state, SquadronState sq) =>
        state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side && s.Status == ShipStatus.Active)
            .OrderBy(s => s.Id.Value).FirstOrDefault();

    public static int LostShips(BattleState state, SquadronState sq) =>
        state.Ships.Count(s => s.Squadron == sq.Id && s.Side == sq.Side && s.Status is ShipStatus.Destroyed or ShipStatus.Wreck);

    /// <summary>
    /// Difficulté : 100, plus 10 par tranche de 4 points de commandement au-delà de la capacité du chef (n° 647, 148,
    /// 714 ; Retenu CODE : la tranche du n° 148 remplace le vaisseau du n° 647, une tranche pèse à peu près un escorteur).
    /// </summary>
    public static int Difficulty(BattleState state, SquadronState sq) =>
        BaseDifficulty + DifficultyPerShip * FormationCommand.Bands(state, sq);

    /// <summary>
    /// Contexte (n° 647) : −10 par vaisseau perdu depuis le dernier jet, −10 si ébranlée, −10 si le pavillon est aveugle
    /// sur la piste visée (fantôme cet impulse), +10 en cas de surprise à l'engagement, +10 en supériorité numérique.
    /// </summary>
    public static List<MoveModifier> Context(BattleState state, SquadronState sq, bool engagement)
    {
        var context = new List<MoveModifier>();
        int lost = LostShips(state, sq) - sq.LostAtLastRoll;
        if (lost > 0) context.Add(new MoveModifier("losses", -ContextStep * lost));
        if (sq.Cohesion < CohesionThresholds.Shaken) context.Add(new MoveModifier("shaken", -ContextStep));
        var table = state.ContactsOf(sq.Side);
        if (sq.TargetTrack is { } track && table.Find(track) is { } c && c.IsGhost(state.Impulse))
            context.Add(new MoveModifier("flagship-blind", -ContextStep));
        var own = state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side && s.Status == ShipStatus.Active).ToList();
        if (engagement)
        {
            // Surprise : aucun camp adverse ne voit cet impulse un vaisseau de l'escadre.
            bool seen = state.Contacts.Where(kv => kv.Key != sq.Side)
                .Any(kv => own.Any(s => kv.Value.Find(s.Id.Value) is { } k && !k.IsGhost(state.Impulse)));
            if (!seen) context.Add(new MoveModifier("surprise", ContextStep));
        }
        int enemiesSeen = table.Tracks.Count(t => !t.IsGhost(state.Impulse));
        if (enemiesSeen > 0 && own.Count > enemiesSeen) context.Add(new MoveModifier("superiority", ContextStep));
        return context;
    }

    /// <summary>
    /// Lance le move (une fois par impulse et par escadre : un second ordre du même impulse réutilise l'issue),
    /// l'inscrit au journal (n° 650) et applique le coût d'un compromis.
    /// <paramref name="initiativeImpulse"/> est l'impulse où un chef prudent cède l'initiative.
    /// </summary>
    public static MoveOutcome Roll(BattleState state, SquadronState sq, string reason, bool engagement, int initiativeImpulse, BattleJournal journal) =>
        RollResult(state, sq, reason, engagement, initiativeImpulse, journal).Outcome;

    public static MoveResult RollResult(BattleState state, SquadronState sq, string reason, bool engagement, int initiativeImpulse, BattleJournal journal)
    {
        if (sq.LastRollImpulse == state.Impulse && sq.LastResult is { } already) return already;
        var c = sq.Commander;
        var check = new MoveCheck(MoveId, c.Charisma, c.Squadron, Difficulty(state, sq), Context(state, sq, engagement));
        var result = Moves.Roll(check, state.Seed, state.Impulse, 1_000_000 + sq.Side.Value * 1000 + sq.Id.Value);
        sq.LastRollImpulse = state.Impulse;
        sq.LastResult = result;
        sq.LostAtLastRoll = LostShips(state, sq);
        journal.Add(state.Impulse, "Commands", "CommandMove", sq.Id.Value, sq.Side.Value, null,
            result.Roll, check.Target, (int)result.Outcome, result.Critical ? 1 : 0, check.Difficulty, check.ContextTotal, ReasonCode(reason));
        if (result.Outcome == MoveOutcome.Compromise)
        {
            if (c.Temperament == Temperament.Prudent) sq.InitiativeLostImpulse = initiativeImpulse;
            else sq.CohesionCost += BoldCohesionCost;
        }
        return result;
    }

    /// <summary>Codes des raisons dans le journal : 0 ordre, 1 engagement, 2 ébranlée, 3 succession, 4 départage.</summary>
    public static int ReasonCode(string reason) => reason switch
    {
        "engagement" => 1,
        "shaken" => 2,
        "succession" => 3,
        "contest" => 4,
        _ => 0,
    };

    /// <summary>
    /// Malus d'escadre de l'impulse, en points de pourcentage, ajouté à celui du vaisseau (n° 648) : dépassement de la
    /// capacité de commandement de la formation (n° 148), plus 10 si l'escadre a perdu l'initiative, plus le malus
    /// d'une station en rotation (n° 758).
    /// </summary>
    public static int PenaltyPercent(BattleState state, ShipState ship)
    {
        int rotation = StationRotation.FirePenalty(ship);
        if (state.SquadronOf(ship) is not { } sq) return rotation;
        int initiative = sq.InitiativeLostImpulse == state.Impulse ? InitiativeLossPenalty : 0;
        return sq.OverflowPercent + initiative + rotation;
    }
}

/// <summary>Seuils de jeu partagés 50/25/5 (n° 562) appliqués à la Cohésion d'escadre.</summary>
public static class CohesionThresholds
{
    public const int Shaken = 50, Withdraw = 25, Rout = 5;
}

/// <summary>
/// « Émerger » (n° 651) : perception + Astrogation contre 100, une fois par escadre du camp arrivant, avant le premier
/// impulse. Réussite : au point voulu. Compromis : l'escadre arrive décalée d'un rayon de zone. Échec : à deux rayons,
/// et chaque vaisseau dispersé d'au plus un rayon. Les directions sont tirées de la graine.
/// </summary>
public static class Navigation
{
    public const string EmergeMoveId = "navigation.emerge";

    public static void Emerge(BattleState state, BattleJournal journal)
    {
        if (state.Emergences.Count == 0 || state.EmergenceResolved) return;
        state.EmergenceResolved = true;
        // Chaque arrivant émerge dans sa zone (n° 1828), camp par camp dans l'ordre des zones.
        foreach (var zone in state.Emergences)
        foreach (var sq in state.Squadrons.Where(q => q.Side == zone.Side).OrderBy(q => q.Id.Value))
        {
            var c = sq.Commander;
            var check = new MoveCheck(EmergeMoveId, c.Perception, c.Astrogation, SquadronCommand.BaseDifficulty, []);
            int actor = 2_000_000 + sq.Side.Value * 1000 + sq.Id.Value;
            var result = Moves.Roll(check, state.Seed, 0, actor);
            double shift = result.Outcome switch
            {
                MoveOutcome.Success => 0,
                MoveOutcome.Compromise => zone.Radius,
                _ => 2 * zone.Radius,
            };
            var rng = new RngStream(state.Seed, DrawPurpose.Scenario, 0, actor);
            var offset = shift > 0 ? Vec2.FromHeading(rng.NextUniform() * 2 * Math.PI) * shift : Vec2.Zero;
            foreach (var ship in state.Ships.Where(s => s.Squadron == sq.Id && s.Side == sq.Side).OrderBy(s => s.Id.Value))
            {
                var scatter = result.Outcome == MoveOutcome.Failure
                    ? Vec2.FromHeading(rng.NextUniform() * 2 * Math.PI) * (rng.NextUniform() * zone.Radius)
                    : Vec2.Zero;
                ship.Position += offset + scatter;
            }
            journal.Add(0, "Commands", "Emerged", sq.Id.Value, sq.Side.Value, null,
                result.Roll, check.Target, (int)result.Outcome, result.Critical ? 1 : 0, offset.X, offset.Y);
        }
    }
}
