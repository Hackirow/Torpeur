namespace SpaceOpera.Core.Definitions;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Affrontement décrit dans scenarios.json : carte (points de sortie), camps, escadres et leurs vaisseaux,
/// zone d'émersion de l'arrivant, budget en points par camp et nombre de graines d'un lot de duels.
/// Durée : un engagement dure de 24 à 72 h (n° 654) ; la durée d'un round est un paramètre (60 s par défaut,
/// à confirmer). Les valeurs par round des modèles (accélération, endurance, rechargement) sont calibrées
/// pour un round de 60 s : changer la durée du round ne change pour l'instant que le nombre de rounds.
/// </summary>
public sealed record ScenarioDef(
    string Id,
    string Description,
    int DurationHours,
    int RoundSeconds,
    int Seeds,
    int? Defender,
    int? Budget,
    IReadOnlyList<Vec2> ExitPoints,
    double ExitRadius,
    ScenarioEmergence? Emergence,
    IReadOnlyList<ScenarioSquadron> Squadrons)
{
    public const int MinDurationHours = 24;
    public const int MaxDurationHours = 72;
    public const int DefaultRoundSeconds = 60;

    /// <summary>Limite imposée en rounds, pour les tests et les essais courts ; sinon déduite de la durée.</summary>
    public int? RoundLimit { get; init; }

    /// <summary>Nombre de rounds de l'engagement : durée × 3 600 ÷ durée du round, sauf limite imposée.</summary>
    public int MaxRounds => RoundLimit ?? DurationHours * 3600 / RoundSeconds;
}

/// <summary>Zone d'émersion : la masse vue par le défenseur est celle des vaisseaux du camp arrivant (n° 372).</summary>
public sealed record ScenarioEmergence(int Side, Vec2 Center, double Radius);

public sealed record ScenarioSquadron(
    int Id,
    int Side,
    string Doctrine,
    Mission Mission,
    IReadOnlyList<Vec2> Waypoints,
    IReadOnlyList<ScenarioShip> Ships,
    Battle.Commander? Commander = null,
    NavalEchelon Echelon = NavalEchelon.Escadre,
    string? Plan = null,
    Emission Emission = Emission.Normal,
    Maneuver? Maneuver = null,
    int EngagementRange = 0);

/// <summary>Cap en degrés dans le fichier, 0 = proue vers +X.</summary>
public sealed record ScenarioShip(string Design, Vec2 Position, double HeadingDegrees);
