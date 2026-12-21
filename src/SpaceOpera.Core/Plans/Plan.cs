namespace SpaceOpera.Core.Plans;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>
/// Briques d'étape de la tranche 1 (n° 728) : se déplacer, tenir, attaquer, escorter, attendre, plus chercher (n° 725).
/// Débarquer et ravitailler attendent le terrestre et la logistique.
/// </summary>
public enum StepBrick { Move, Hold, Attack, Escort, Wait, Search }

/// <summary>
/// Consigne d'une étape de défense (n° 1546) : tenir à tout prix (aucun refus, retrait seulement en débandade),
/// harceler (tenir sa distance et frapper, rompre devant l'approche) ou poste avancé (signaler le contact puis fuir
/// à tout prix). Sans consigne, la défense suit les règles communes.
/// </summary>
public enum DefenseOrder { HoldAtAllCosts, Harass, Outpost }

/// <summary>
/// Conditions de passage ou d'abandon (n° 462, 728) : une date (impulse atteint ou durée écoulée dans l'étape),
/// un événement (contact vu, arrivée au dernier point, vaisseau perdu) ou un seuil (pertes, Cohésion, stock d'une soute :
/// munitions, et toute autre ressource de soute, comme l'ordonnance des lanceurs, n° 723).
/// </summary>
public enum ConditionKind
{
    Impulse, Elapsed, Contact, Arrival, ShipLost, LossPercentAtLeast, CohesionBelow, StockBelowPercent,
    /// <summary>Jauges d'état de la formation sous un seuil (n° 764, 766).</summary>
    OffenseBelow, DefenseBelow, ManeuverBelow,
}

/// <summary>
/// Une condition et sa valeur (impulse, nombre d'impulses ou seuil sur 100 ; inutile pour les événements).
/// <see cref="Stock"/> ne sert qu'à StockBelowPercent : la ressource de soute surveillée.
/// </summary>
public sealed record PlanCondition(ConditionKind Kind, int Value = 0, StockKind Stock = StockKind.Ammo);

/// <summary>
/// Étape d'un plan (n° 461, 464, 721) : une brique, ses points de passage, une posture, une condition de passage,
/// une condition d'abandon et un repli, puis une suite après réussite et une autre après compromis ou échec du jet.
/// Elle peut fixer l'émission de l'escadre (n° 752) : une approche en infiltration, par exemple, et porter la
/// consigne d'une défense (n° 1546).
/// Les suites et le repli désignent une étape du même plan par son identifiant ; vides, on passe à l'étape suivante.
/// </summary>
public sealed record StepDef(
    string Id,
    StepBrick Brick,
    IReadOnlyList<Vec2> Waypoints,
    Posture? Posture = null,
    PlanCondition? Pass = null,
    PlanCondition? Abort = null,
    string? Fallback = null,
    string? OnSuccess = null,
    string? OnSetback = null,
    Emission? Emission = null,
    DefenseOrder? Order = null);

/// <summary>
/// Plan (n° 450, 461) : une suite d'étapes, la même donnée pour le joueur et pour l'IA (n° 727). Les plans types
/// sont dans plans.json et rattachés à la doctrine (n° 455, 728).
/// </summary>
public sealed record PlanDef(string Id, IReadOnlyList<StepDef> Steps)
{
    public int IndexOf(string? stepId)
    {
        if (stepId is null) return -1;
        for (int i = 0; i < Steps.Count; i++)
            if (Steps[i].Id == stepId) return i;
        return -1;
    }

    /// <summary>Erreurs de forme : plan vide, identifiants d'étape en double, renvoi vers une étape absente.</summary>
    public IEnumerable<string> Validate()
    {
        if (Steps.Count == 0) yield return $"{Id} : plan sans étape";
        foreach (var dup in Steps.GroupBy(s => s.Id).Where(g => g.Count() > 1))
            yield return $"{Id} : étape en double {dup.Key}";
        foreach (var step in Steps)
            foreach (var reference in new[] { step.Fallback, step.OnSuccess, step.OnSetback })
                if (reference is not null && IndexOf(reference) < 0)
                    yield return $"{Id} : l'étape {step.Id} renvoie vers {reference}, absente";
    }
}
