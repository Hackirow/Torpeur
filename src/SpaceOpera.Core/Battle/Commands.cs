namespace SpaceOpera.Core.Battle;

/// <summary>Commande émise par l'IA comme par un joueur : mêmes règles pour tous.</summary>
public interface ICommand
{
    ShipId? Ship { get; }
}

/// <summary>Poussée demandée, en fraction de la poussée maximale, et cap visé : la face la plus proche de l'angle (n° 1361).</summary>
public sealed record SetThrust(ShipId Target, double Throttle, double Heading) : ICommand
{
    public ShipId? Ship => Target;
}

/// <summary>Désigne la piste que les armes du vaisseau visent en priorité.</summary>
public sealed record FireAt(ShipId Target, int TrackId) : ICommand
{
    public ShipId? Ship => Target;
}

/// <summary>Choisit le flanc dont les armes sont servies en énergie (bâbord ou tribord).</summary>
public sealed record EngageFlank(ShipId Target, Definitions.Sector Flank) : ICommand
{
    public ShipId? Ship => Target;
}

/// <summary>
/// Lance des parasites prêts d'un modèle pour une mission (n° 655) : piste visée (frappe, supériorité,
/// reconnaissance) ou point à tenir ou à éclairer (protection, reconnaissance). Sans point, la protection tient le porteur.
/// </summary>
public sealed record LaunchParasites(ShipId Target, string ParasiteId, int Count, Definitions.ParasiteMission Mission,
    int? TrackId = null, Geometry.Vec2? Area = null) : ICommand
{
    public ShipId? Ship => Target;
}

/// <summary>
/// Rappelle les parasites en vol d'un porteur (n° 1650) : chaque essaim encore dehors rentre au porteur, sans attendre
/// la fin de sa mission. Il n'y a pas de jet : c'est un ordre de bord, comme une sortie.
/// Avec <see cref="AttacksOnly"/>, seules rentrent les frappes et les supériorités (n° 2065) : la protection et la
/// reconnaissance continuent.
/// </summary>
public sealed record RecallParasites(ShipId Target, bool AttacksOnly = false) : ICommand
{
    public ShipId? Ship => Target;

    /// <summary>Missions qui vont au contact de l'ennemi.</summary>
    public static bool IsAttack(Definitions.ParasiteMission mission) =>
        mission is Definitions.ParasiteMission.Strike or Definitions.ParasiteMission.Superiority;
}

/// <summary>Commande d'escadre (couches mission et escadre) : elle ne vise pas un vaisseau.</summary>
public interface ISquadronCommand : ICommand
{
    SquadronId Squadron { get; }
}

public sealed record SetMission(SquadronId Squadron, Definitions.Mission Mission, IReadOnlyList<Geometry.Vec2> Waypoints) : ISquadronCommand
{
    public ShipId? Ship => null;
}

public sealed record SetPosture(SquadronId Squadron, Definitions.Posture Posture) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>Sixième de tour d'une station (n° 758, 1361) : +1 sens horaire à l'écran, −1 sens inverse.</summary>
public sealed record RotateStation(ShipId StationId, int Quarters) : ICommand
{
    public ShipId? Ship => StationId;
}
/// <summary>
/// Détache un vaisseau de la ligne (n° 765) : il gagne le point de sortie le plus proche et quitte le combat, sans
/// que son escadre rompe. C'est un ordre : il passe par le jet de commandement.
/// </summary>
public sealed record DetachShip(SquadronId Squadron, ShipId Detached) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>Émission de l'escadre (n° 752, posture d'infiltration) : un changement passe par le jet de commandement.</summary>
public sealed record SetEmission(SquadronId Squadron, Definitions.Emission Emission) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>Manœuvre de l'escadre et piste visée par tous ses vaisseaux.</summary>
public sealed record SetManeuver(SquadronId Squadron, Definitions.Maneuver Maneuver, int? TrackId) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>
/// Distance de combat choisie par l'escadre (n° 777, combat parallèle), en unités de carte ; 0 = celle de ses armes de prédilection.
/// Réglage de conduite, pas un nouvel ordre : pas de jet de commandement (Retenu CODE).
/// </summary>
public sealed record SetEngagementRange(SquadronId Squadron, int Range) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>
/// Refus d'attaquer (n° 746, 2065) : l'avantage perçu est sous le seuil du suicide. La commande ne change rien à la
/// bataille : elle inscrit la décision au journal, avec sa cause. <see cref="Parasites"/> dit que seuls les parasites
/// de l'escadre refusent ; sinon c'est l'escadre, ou le vaisseau qui en reste.
/// </summary>
public sealed record DeclineAttack(SquadronId Squadron, int Advantage, int Threshold, bool Parasites = false) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>Part des tirs d'interception réservée, en % entier.</summary>
public sealed record SetInterceptShare(SquadronId Squadron, int Percent) : ISquadronCommand
{
    public ShipId? Ship => null;
}

public sealed record SetEnergyPriority(SquadronId Squadron, IReadOnlyList<Definitions.EnergyUse> Order) : ISquadronCommand
{
    public ShipId? Ship => null;
}

/// <summary>
/// Affecte un plan à une escadre (n° 727, 728) : le joueur comme l'IA. <see cref="Scores"/> porte, en option, les notes
/// qui ont fait choisir le plan ; elles sont inscrites au journal pour la chronique (n° 735).
/// </summary>
public sealed record AssignPlan(SquadronId Squadron, Plans.PlanDef Plan, IReadOnlyList<double>? Scores = null) : ICommand
{
    public ShipId? Ship => null;
}
