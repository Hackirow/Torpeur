namespace SpaceOpera.Ai;

using System.Globalization;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;
using SpaceOpera.Core.Plans;

/// <summary>
/// Chronique des intentions de l'IA (n° 735) : elle raconte en français, impulse par impulse, ce que chaque camp a
/// décidé et pourquoi : évaluation de la couche nation (cause, avantage perçu, plan retenu et ses deux rivaux, refus),
/// étapes commencées, franchies ou abandonnées, replis, vaisseaux retirés, ruptures. C'est un outil de mise au point :
/// le joueur n'y a pas accès (n° 739). Elle lit le journal et les évaluations, jamais l'état de la bataille.
/// </summary>
public static class Chronicle
{
    public static IReadOnlyList<string> Tell(BattleJournal journal, IEnumerable<NationAi> nations, BattleOutcome? outcome = null)
    {
        // À impulse égal : l'évaluation d'abord (elle cause l'affectation), puis les événements dans l'ordre du journal.
        var lines = new List<(int Impulse, int Order, long Seq, string Text)>();
        long seq = 0;
        foreach (var nation in nations.OrderBy(n => n.Side.Value))
            foreach (var e in nation.Evaluations)
                lines.Add((e.Impulse, 0, seq++, $"camp {nation.Side.Value}, escadre {e.Squadron.Value} : {Evaluation(e)}"));
        foreach (var e in journal.Events)
            if (Event(e) is { } text)
                lines.Add((e.Impulse, 1, e.Id.Value, text));
        var told = lines.OrderBy(l => l.Impulse).ThenBy(l => l.Order).ThenBy(l => l.Seq)
            .Select(l => $"Impulse {l.Impulse}, {l.Text}").ToList();
        if (outcome is not null)
            told.Add(outcome.Winner is { } winner ? $"Fin : le camp {winner.Value} l'emporte ({Reason(outcome.Reason)})."
                : $"Fin : pas de vainqueur ({Reason(outcome.Reason)}).");
        return told;
    }

    private static string Evaluation(Evaluation e)
    {
        string head = $"{Cause(e.Cause)}, avantage perçu {e.Advantage} sur 100.";
        // Goût du risque en trois couches (n° 1547) : d'où vient la posture.
        if (e.Risk is { } r)
            head += $" Goût du risque {r.Total} : nation {r.Nation}, culture {Signed(r.Culture)}, personne aux commandes {Signed(r.Person)}.";
        if (e.Refused) return $"{head} Attaquer serait suicidaire : l'escadre refuse la rencontre et gagne la sortie.";
        var podium = e.Ranked.GroupBy(c => c.PlanId).Select(g => g.First()).Take(3).ToList();
        if (podium.Count == 0) return $"{head} Aucun plan de la doctrine ne sert la mission : l'escadre la poursuit sans plan.";
        string rivals = podium.Count == 1 ? "sans rival" : "devant " + string.Join(" et ", podium.Skip(1).Select(Scored));
        return e.Assigned
            ? $"{head} Plan retenu : {Scored(podium[0])}, en posture {Posture(podium[0].Posture)}, {rivals}."
            : $"{head} Le plan en cours est gardé ; meilleur candidat : {Scored(podium[0])}.";
    }

    private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Note à la française (virgule décimale), sans dépendre des cultures installées sur la machine.</summary>
    private static string Scored(Candidate c) =>
        $"« {c.PlanId} » ({c.Score.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')})";

    private static string? Event(BattleEvent e)
    {
        int V(int i) => i < e.Values.Count ? (int)e.Values[i] : -1;
        return e.Type switch
        {
            "PlanAssigned" => $"camp {e.Target}, escadre {e.Source} : reçoit un plan en {V(0)} étape{(V(0) > 1 ? "s" : "")}.",
            "StepStarted" => $"camp {e.Target}, escadre {e.Source} : commence l'étape {V(0) + 1}, {Brick((StepBrick)V(1))}.",
            "StepPassed" => $"camp {e.Target}, escadre {e.Source} : étape {V(0) + 1} franchie ({Outcome((MoveOutcome)V(1))})"
                + (V(2) < 0 ? ", c'était la dernière." : $", passe à l'étape {V(2) + 1}."),
            "StepAbandoned" => $"camp {e.Target}, escadre {e.Source} : abandonne l'étape {V(0) + 1} (pertes {V(1)} %, Cohésion {V(2)})"
                + (V(3) < 0 ? ", sans repli prévu." : $", se replie sur l'étape {V(3) + 1}."),
            "PlanAbandoned" => $"camp {e.Target}, escadre {e.Source} : plan abandonné, la suite revient au commandement.",
            "PlanCompleted" => $"camp {e.Target}, escadre {e.Source} : plan accompli.",
            "EmissionSet" => $"camp {e.Target}, escadre {e.Source} : passe en émission {Emission((Emission)V(1))}.",
            "ParasitesRecalled" => $"le vaisseau {V(1)} rappelle ses parasites ({V(0)}) avant de rompre.",
            // Le refus de l'escadre est déjà raconté par son évaluation ; celui de ses parasites ne l'est qu'ici.
            "StrikeDeclined" => $"camp {e.Target}, escadre {e.Source} : ses parasites refusent d'attaquer, l'avantage perçu est de {V(0)} pour {V(1)} au moins.",
            "ShipDetached" => $"escadre {e.Target} : le vaisseau {e.Source} n'apporte plus rien au combat, il est détaché vers la sortie.",
            "ShipEscaped" => $"le vaisseau {e.Source} quitte le combat par le point de sortie.",
            "SquadronBroken" => $"escadre {e.Source} : rompue (pertes {V(0)} % pour {V(1)} % acceptés, Cohésion {V(2)}), elle se désengage.",
            "SquadronRouted" => $"escadre {e.Source} : en débandade (pertes {V(0)} %, Cohésion {V(2)}).",
            _ => null,
        };
    }

    private static string Cause(EvaluationCause cause) => cause switch
    {
        EvaluationCause.Start => "début de la bataille",
        EvaluationCause.PlanEnded => "plan terminé",
        EvaluationCause.NewContact => "nouveau contact",
        EvaluationCause.ContactRefined => "contact mieux connu",
        EvaluationCause.ContactLost => "contact perdu",
        EvaluationCause.AllyGone => "plus d'alliée en repli à couvrir",
        EvaluationCause.AllyRetreats => "une alliée en repli à couvrir",
        _ => "vaisseau perdu",
    };

    private static string Posture(Posture posture) => posture switch
    {
        Core.Definitions.Posture.Cautious => "prudente",
        Core.Definitions.Posture.Aggressive => "agressive",
        _ => "équilibrée",
    };

    private static string Brick(StepBrick brick) => brick switch
    {
        StepBrick.Move => "se déplacer",
        StepBrick.Hold => "tenir",
        StepBrick.Attack => "attaquer",
        StepBrick.Escort => "escorter",
        StepBrick.Wait => "attendre",
        _ => "chercher",
    };

    private static string Outcome(MoveOutcome outcome) => outcome switch
    {
        MoveOutcome.Success => "réussite",
        MoveOutcome.Failure => "échec",
        _ => "compromis",
    };

    private static string Emission(Emission emission) => emission switch
    {
        Core.Definitions.Emission.Silent => "silencieuse",
        Core.Definitions.Emission.Reduced => "réduite",
        _ => "normale",
    };

    private static string Reason(string reason) => reason switch
    {
        "AttackerRepelled" => "l'attaquant est repoussé",
        "DefenderEliminated" => "le défenseur est éliminé",
        "ImpulseLimit" => "limite de durée atteinte",
        "Stalemate" => "point mort, victoire pour personne",
        "LastSideStanding" => "dernier camp en ligne",
        "MutualDestruction" => "destruction mutuelle",
        _ => reason,
    };
}
