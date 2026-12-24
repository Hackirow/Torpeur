namespace SpaceOpera.Core.Definitions;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Affrontement décrit dans scenarios.json : carte (points de sortie), camps, escadres et leurs vaisseaux,
/// zone d'émersion de l'arrivant, budget en points par camp et nombre de graines d'un lot de duels.
/// Durée : un engagement dure de 1 à 3 cycles, soit 2 000 à 6 000 impulses (n° 1223, remplace les 24 à 72 h du n° 654).
/// Les valeurs par impulse des modèles (accélération, endurance, rechargement) sont celles de l'ancien round.
/// </summary>
public sealed record ScenarioDef(
    string Id,
    string Description,
    int DurationCycles,
    int Seeds,
    int? Defender,
    int? Budget,
    IReadOnlyList<Vec2> ExitPoints,
    double ExitRadius,
    ScenarioEmergence? Emergence,
    IReadOnlyList<ScenarioSquadron> Squadrons)
{
    public const int MinDurationCycles = 1;
    public const int MaxDurationCycles = 3;

    /// <summary>Limite imposée en impulses, pour les tests et les essais courts ; sinon déduite de la durée.</summary>
    public int? ImpulseLimit { get; init; }

    /// <summary>
    /// Brouillage ambiant de la carte, en pourcentage du bruit de détection (n° 1655, mêlée ; nébuleuse n° 1377) :
    /// 100 double le bruit, donc divise par deux le rapport signal sur bruit. 0 par défaut (Retenu CODE).
    /// </summary>
    public int ClutterPercent { get; init; }

    /// <summary>Zones d'émersion des autres arrivants, une par camp (n° 1828) ; « emergence » peut être une liste.</summary>
    public IReadOnlyList<ScenarioEmergence> MoreEmergences { get; init; } = [];

    /// <summary>Postures déclarées entre paires de camps (n° 1826) ; une paire absente est ennemie.</summary>
    public IReadOnlyList<ScenarioPosture> Postures { get; init; } = [];

    /// <summary>Règle d'engagement des camps envers les neutres (n° 1770) ; riposte par défaut.</summary>
    public IReadOnlyList<ScenarioEngagement> Engagements { get; init; } = [];

    /// <summary>Nombre d'impulses de l'engagement : 2 000 par cycle, sauf limite imposée.</summary>
    public int MaxImpulses => ImpulseLimit ?? DurationCycles * UniversalClock.ImpulsesPerCycle;
}

/// <summary>Zone d'émersion : la masse vue par le défenseur est celle des vaisseaux du camp arrivant (n° 372).</summary>
public sealed record ScenarioEmergence(int Side, Vec2 Center, double Radius);

/// <summary>Posture entre deux camps, dans scenarios.json : <c>{"sides": [0, 2], "posture": "Ally"}</c>.</summary>
public sealed record ScenarioPosture(int SideA, int SideB, Battle.SidePosture Posture);

/// <summary>Règle d'engagement d'un camp : <c>{"side": 2, "rule": "Free"}</c>.</summary>
public sealed record ScenarioEngagement(int Side, Battle.EngagementRule Rule);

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
    int EngagementRange = 0,
    int Experience = Battle.CrewExperience.Default);

/// <summary>Cap en degrés dans le fichier, 0 = proue vers +X.</summary>
public sealed record ScenarioShip(string Design, Vec2 Position, double HeadingDegrees);
