namespace SpaceOpera.Core.State;

/// <summary>Sorte d'étape d'un trajet (n° 1397, 1830).</summary>
public enum LegKind
{
    /// <summary>Plongée vers un système de la même constellation.</summary>
    DiveToSystem,
    /// <summary>Plongée vers l'embouchure d'un tunnel de la même constellation.</summary>
    DiveToMouth,
    /// <summary>Saut par un tunnel, vers l'autre constellation.</summary>
    Jump,
}

/// <summary>
/// Étape d'un trajet : sa sorte, sa cible (système pour une plongée vers un système, tunnel sinon) et sa durée en
/// cycles.
/// </summary>
public sealed record Leg(LegKind Kind, string Target, int Cycles);

/// <summary>Règle d'engagement d'une force envers les neutres (n° 1770, 1930) : jamais, en riposte, ou feu libre.</summary>
public enum Engagement { Never, ReturnFire, Free }

/// <summary>Départ prévu : la force quittera son système au cycle dit, pour arriver avec d'autres (n° 1928).</summary>
public sealed record PlannedMove(string Destination, long DepartAt);

/// <summary>
/// Force : un groupe de vaisseaux d'une nation qui se déplace ensemble sur la carte stratégique. Elle est dans un
/// système, ou en route ; en route, elle ne peut être ni jointe ni redirigée (n° 179).
/// </summary>
public sealed class Force
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Nation { get; init; }
    /// <summary>Vaisseaux de la force, par identifiant.</summary>
    public List<int> Ships { get; init; } = [];
    /// <summary>
    /// Vitesse de plongée, en hexagones stellaires par cycle (n° 1830). Valeur de départ 1 : trois fois plus lente
    /// que le tunnel, qui parcourt 3 hexagones de ligne par cycle de transit (n° 1399). Le distorpeur l'augmentera.
    /// </summary>
    public int DiveSpeed { get; init; } = 1;
    /// <summary>Système où se trouve la force ; null quand elle est en route.</summary>
    public string? Location { get; set; }
    /// <summary>
    /// Règle d'engagement envers les neutres (n° 1930) ; en riposte par défaut. Le feu libre ne vaut que dans un
    /// système sans propriétaire, sauvage ou en cours de colonisation : on ne se bat pas pour une province.
    /// </summary>
    public Engagement Engagement { get; set; } = Engagement.ReturnFire;
    /// <summary>
    /// La force vient de passer en feu libre : si une autre nation est déjà dans son système, le contact se lève au
    /// prochain cycle, sans attendre une arrivée. Les déplacements l'effacent.
    /// </summary>
    public bool SeeksContact { get; set; }
    /// <summary>Cycle de sa dernière arrivée dans un système ; sert à dire qui était là avant (n° 1828).</summary>
    public long? ArrivedAt { get; set; }
    /// <summary>Départ prévu, ou null. Tant qu'elle n'est pas partie, un autre ordre le remplace.</summary>
    public PlannedMove? Planned { get; set; }
    /// <summary>Étapes qui restent à parcourir, la première étant en cours.</summary>
    public List<Leg> Route { get; init; } = [];
    /// <summary>Cycles qui restent sur l'étape en cours.</summary>
    public int CyclesLeft { get; set; }

    /// <summary>
    /// Vaisseaux coloniaux que la force porte (n° 1851). Un simple nombre : le vaisseau colonial reste à concevoir,
    /// avec les autres vaisseaux civils.
    /// </summary>
    public int ColonyShips { get; set; }
    /// <summary>Chargement de chacun de ses vaisseaux coloniaux (n° 1943) ; null pour le chargement type.</summary>
    public ColonyCargo? ColonyCargo { get; init; }

    public bool IsUnderway => Route.Count > 0;
}

/// <summary>
/// Colonie en cours d'installation dans un système sauvage (n° 1851). Elle devient une province quand son décompte
/// tombe à zéro ; une force étrangère présente le suspend.
/// </summary>
public sealed class Colony
{
    public required string System { get; init; }
    public required string Nation { get; init; }
    /// <summary>Cycles d'installation qui restent.</summary>
    public int CyclesLeft { get; set; }
    /// <summary>Vrai tant qu'une force étrangère est dans le système : sert à n'écrire au journal que le changement.</summary>
    public bool Suspended { get; set; }
    /// <summary>Cycles de suspension d'affilée (n° 1954) ; remis à zéro quand la colonie reprend.</summary>
    public int SuspendedCycles { get; set; }
}
