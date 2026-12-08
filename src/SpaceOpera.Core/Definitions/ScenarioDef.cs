namespace SpaceOpera.Core.Definitions;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Affrontement décrit dans scenarios.json : carte (points de sortie), camps, escadres et leurs vaisseaux,
/// zone d'émersion de l'arrivant, budget en points par camp et nombre de graines d'un lot de duels.
/// </summary>
public sealed record ScenarioDef(
    string Id,
    string Description,
    int MaxRounds,
    int Seeds,
    int? Defender,
    int? Budget,
    IReadOnlyList<Vec2> ExitPoints,
    double ExitRadius,
    ScenarioEmergence? Emergence,
    IReadOnlyList<ScenarioSquadron> Squadrons);

/// <summary>Zone d'émersion : la masse vue par le défenseur est celle des vaisseaux du camp arrivant (n° 372).</summary>
public sealed record ScenarioEmergence(int Side, Vec2 Center, double Radius);

public sealed record ScenarioSquadron(
    int Id,
    int Side,
    string Doctrine,
    Mission Mission,
    IReadOnlyList<Vec2> Waypoints,
    IReadOnlyList<ScenarioShip> Ships,
    Battle.Commander? Commander = null);

/// <summary>Cap en degrés dans le fichier, 0 = proue vers +X.</summary>
public sealed record ScenarioShip(string Design, Vec2 Position, double HeadingDegrees);
