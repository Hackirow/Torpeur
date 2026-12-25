namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

public readonly record struct ShipId(int Value);
public readonly record struct SideId(int Value);
public readonly record struct SquadronId(int Value);

/// <summary>Zone d'émersion : centre, rayon, camp arrivant et masse totale visible du défenseur (n° 372).</summary>
public sealed record EmergenceZone(Vec2 Center, double Radius, SideId Side, double Mass);

public enum ShipStatus { Active, Wreck, Destroyed, Escaped }

/// <summary>
/// État d'un vaisseau en bataille. Classe mutable : <see cref="BattleRules.Step"/> la modifie en place.
/// </summary>
public sealed class ShipState
{
    public required ShipId Id { get; init; }
    public required SideId Side { get; init; }
    public required SquadronId Squadron { get; init; }
    public required ShipDesign Design { get; init; }

    /// <summary>Hexagone occupé (n° 1356, 1363).</summary>
    public Hex Hex { get; set; }
    /// <summary>Vitesse : vecteur en hexagones par impulse, conservé d'un impulse à l'autre (n° 1361).</summary>
    public Hex Speed { get; set; }
    /// <summary>Cap : face vers laquelle regarde la proue, 0 à 5 (n° 1359).</summary>
    public int Facing { get; set; } = 1;
    /// <summary>Poussée pas encore convertie en vitesse, en centièmes d'hexagone par impulse (Retenu CODE).</summary>
    public int ThrustCredit { get; set; }

    /// <summary>Centre de l'hexagone dans le plan. L'écriture place le vaisseau dans l'hexagone qui contient le point.</summary>
    public Vec2 Position { get => Hex.ToPlane(); set => Hex = Hex.FromPlane(value); }
    /// <summary>Vitesse dans le plan. L'écriture l'arrondit à un vecteur d'hexagones.</summary>
    public Vec2 Velocity { get => Speed.ToPlane(); set => Speed = Hex.FromPlane(value); }
    /// <summary>Cap en radians dans le plan (0 = est, sens horaire à l'écran). L'écriture prend la face la plus proche.</summary>
    public double Heading { get => Hex.FaceAngle(Facing); set => Facing = Hex.FaceOfAngle(value); }

    public double Mass { get; init; }
    /// <summary>Poussée disponible cet impulse. Recalculée par la phase d'énergie quand le vaisseau a des modules.</summary>
    public double Thrust { get; set; }
    public ShipStatus Status { get; set; } = ShipStatus.Active;

    /// <summary>Modules instanciés. Vide pour un vaisseau de test réduit à sa masse et sa poussée.</summary>
    public ComponentState[] Components { get; init; } = [];
    /// <summary>Flanc dont les armes sont servies en énergie (Retenu CODE : bâbord par défaut).</summary>
    public Sector EngagedFlank { get; set; } = Sector.Port;
    /// <summary>Énergie produite et dépensée cet impulse (phase 2) ; la dépense nourrit la détection adverse.</summary>
    public int EnergyProduced { get; set; }
    /// <summary>Combustion du générateur pas encore prélevée au réservoir (<see cref="Energy.BurnPerFuel"/> = 1 condensat).</summary>
    public int FuelBurn { get; set; }
    /// <summary>Générateur arrêté faute de condensat (n° 1232).</summary>
    public bool GeneratorDry { get; set; }
    public int EnergySpent { get; set; }
    /// <summary>Expérience de l'équipage, 0 à 100 (n° 1621, 1702) : Rodée par défaut.</summary>
    public int Experience { get; set; } = CrewExperience.Default;
    /// <summary>Sixième de tour en cours d'une station (n° 758, 1361) : +1 sens horaire, −1 sens inverse, 0 sans rotation.</summary>
    public int RotationQuarters { get; set; }
    /// <summary>Impulses de rotation déjà accomplis dans le sixième de tour en cours.</summary>
    public int RotationProgress { get; set; }
    /// <summary>
    /// Bruit de ses tirs et lancements de l'impulse (n° 755) : il s'ajoute à sa signature à la détection de l'impulse
    /// suivant, la détection précédant les tirs dans l'impulse. Remis à zéro au début de la phase de tir.
    /// </summary>
    public int FireNoise { get; set; }
    /// <summary>Émission de son escadre pour l'impulse (n° 752).</summary>
    public Emission Emission { get; set; } = Emission.Normal;
    /// <summary>Détaché de la ligne par son commandant (n° 765) : il sort au premier point de sortie atteint.</summary>
    public bool Detached { get; set; }

    /// <summary>
    /// Stock de bouclier de chaque côté, alimenté par les déflecteurs du secteur (n° 292). Un vaisseau ne porte ses
    /// déflecteurs qu'aux flancs ; une station peut en porter sur chacun de ses trois flancs (n° 1367), d'où le stock
    /// de proue, qui est celui de son flanc A.
    /// </summary>
    public int ShieldPort { get; set; }
    public int ShieldStarboard { get; set; }
    public int ShieldBow { get; set; }

    /// <summary>Côtés qui peuvent porter un bouclier.</summary>
    public static readonly Sector[] ShieldSides = [Sector.Bow, Sector.Starboard, Sector.Port];
    /// <summary>Cases détruites par secteur, pour la pénétration au cœur et l'état du secteur (n° 551).</summary>
    public Dictionary<Sector, int> DestroyedCells { get; init; } = [];
    /// <summary>Solution de tir de l'officier par vaisseau cible engagé, en % (n° 908) : 125, 100 ou 75.</summary>
    public Dictionary<int, int> FireSolutions { get; init; } = [];
    /// <summary>Piste visée, fixée par la commande FireAt ; à défaut, la plus proche dans l'arc.</summary>
    public int? TargetTrack { get; set; }
    /// <summary>Part des tirs des armes d'interception gardée contre salves et essaims, en % (doctrine ; 34 par défaut).</summary>
    public int InterceptReservePercent { get; set; } = 34;
    /// <summary>Rythme de tir des rayons à charge, en % de l'accumulation (doctrine, n° 929).</summary>
    public int RayFirePercent { get; set; } = 100;
    /// <summary>Parasites à bord.</summary>
    public List<HangarEntry> Hangar { get; init; } = [];
    /// <summary>Places de baie occupées par les sorties de l'impulse (n° 1703), remises à zéro à la phase 6.</summary>
    public int LaunchingPlaces { get; set; }
    /// <summary>Ordres de lancement de parasites reçus cet impulse (phase 1 vers phase 6).</summary>
    public List<LaunchParasites> LaunchOrders { get; init; } = [];
    /// <summary>Valeur en points du vaisseau, pour les pertes de l'escadre et la rupture.</summary>
    public int Points { get; init; }
    /// <summary>
    /// Valeur perdue, en points : un vaisseau détruit ou en épave compte en entier, un vaisseau endommagé au prorata de
    /// ses cases détruites (valeur neutralisée).
    /// </summary>
    public int LostPoints => Status is ShipStatus.Destroyed or ShipStatus.Wreck ? Points
        : Design.Cells == 0 ? 0 : Points * DestroyedCells.Values.Sum() / Design.Cells;
    /// <summary>Ordre de service de l'énergie (doctrine de l'escadre).</summary>
    public IReadOnlyList<EnergyUse> EnergyPriority { get; set; } = Doctrine.DefaultEnergyPriority;

    /// <summary>Secteur exposé à une menace : flanc de la station (n° 1367) ou secteur du vaisseau (n° 1359).</summary>
    public Sector ExposedTo(Hex threat) => Design.IsStation
        ? Stations.ExposedFlank(Hex, Facing, threat)
        : HexArcs.ExposedSector(Hex, Facing, threat);

    public int ShieldOf(Sector sector) => sector switch
    {
        Sector.Port => ShieldPort,
        Sector.Starboard => ShieldStarboard,
        Sector.Bow => ShieldBow,
        _ => 0,
    };

    public void SetShield(Sector sector, int value)
    {
        if (sector == Sector.Port) ShieldPort = value;
        else if (sector == Sector.Starboard) ShieldStarboard = value;
        else if (sector == Sector.Bow) ShieldBow = value;
    }

    /// <summary>Stock maximal de bouclier d'un flanc : déflecteurs vivants du secteur.</summary>
    public int ShieldCapacity(Sector sector) =>
        Components.Where(m => m.Sector == sector && m.Functional).Sum(m => m.Def.EffectsOf<Shield>().Sum(s => s.Stock));

    public void ResetShields()
    {
        foreach (var side in ShieldSides) SetShield(side, ShieldCapacity(side));
    }

    public ShipState Clone()
    {
        return new ShipState
        {
            Id = Id, Side = Side, Squadron = Squadron, Design = Design,
            Hex = Hex, Speed = Speed, Facing = Facing, ThrustCredit = ThrustCredit, Mass = Mass, Thrust = Thrust, Status = Status,
            Components = [.. Components.Select(m => m.Clone())], EngagedFlank = EngagedFlank,
            EnergyProduced = EnergyProduced, EnergySpent = EnergySpent, Experience = Experience, FuelBurn = FuelBurn, GeneratorDry = GeneratorDry,
            ShieldPort = ShieldPort, ShieldStarboard = ShieldStarboard, ShieldBow = ShieldBow,
            DestroyedCells = new Dictionary<Sector, int>(DestroyedCells), TargetTrack = TargetTrack,
            InterceptReservePercent = InterceptReservePercent, RayFirePercent = RayFirePercent, Hangar = [.. Hangar.Select(h => h.Clone())], LaunchingPlaces = LaunchingPlaces,
            RotationQuarters = RotationQuarters, RotationProgress = RotationProgress,
            LaunchOrders = [.. LaunchOrders], Points = Points, EnergyPriority = EnergyPriority, Emission = Emission, FireNoise = FireNoise, Detached = Detached,
            FireSolutions = new Dictionary<int, int>(FireSolutions),
        };
    }
}

public sealed class BattleState
{
    public required ulong Seed { get; init; }
    public int Impulse { get; set; }
    public required List<ShipState> Ships { get; init; }
    public int MaxImpulses { get; init; } = 60;
    /// <summary>
    /// Camp défenseur : il gagne à la limite d'impulses ou si l'attaquant n'a plus rien en ligne (n° 71, 122). Avec
    /// plusieurs camps (n° 1828), c'est le contrôleur du système, sinon le camp présent avant le cycle ; ses alliés
    /// défendent avec lui et chaque autre camp est un attaquant distinct. Le rôle se lit par engagement : la scène qui
    /// charge la bataille désigne le défenseur (une flotte qui assiège défend contre les renforts).
    /// </summary>
    public SideId? Defender { get; init; }
    /// <summary>Postures entre camps et règles d'engagement (n° 1826, 1827). Vide : chacun contre tous.</summary>
    public SideRelations Relations { get; init; } = new();
    /// <summary>Valeur perdue par chaque camp, par camp tireur : (victime, tireur) → points (n° 1832, front n° 1738).</summary>
    public SortedDictionary<(int Victim, int By), int> Losses { get; init; } = [];
    /// <summary>Camps dont l'engagement a pris fin : plus aucun ennemi en ligne face à eux (n° 1829).</summary>
    public SortedSet<int> EngagementsEnded { get; init; } = [];
    public List<SwarmState> Swarms { get; init; } = [];
    public int NextSwarmId { get; set; }
    /// <summary>Table de contacts de chaque camp (n° 370) : les IA ne lisent qu'elle.</summary>
    public Dictionary<SideId, ContactTable> Contacts { get; init; } = [];
    public List<SquadronState> Squadrons { get; init; } = [];
    /// <summary>Points de sortie (n° 122) et rayon dans lequel un vaisseau en Disengage quitte le combat.</summary>
    public List<Vec2> ExitPoints { get; init; } = [];
    public double ExitRadius { get; init; } = 20;
    /// <summary>Brouillage ambiant de la carte, en pourcentage du bruit de détection (n° 1655, <see cref="Definitions.ScenarioDef.ClutterPercent"/>).</summary>
    public int ClutterPercent { get; init; }
    /// <summary>Zones d'émersion des arrivants, une par camp : le défenseur voit le centre et la masse de chacune (n° 67, 372, 1828).</summary>
    public IReadOnlyList<EmergenceZone> Emergences { get; init; } = [];
    /// <summary>Première zone d'émersion ; l'écrire remplace la liste par cette seule zone.</summary>
    public EmergenceZone? Emergence { get => Emergences.Count > 0 ? Emergences[0] : null; init => Emergences = value is null ? [] : [value]; }
    /// <summary>Le camp défend-il ? Le défenseur et ses alliés (n° 1828).</summary>
    public bool IsDefending(SideId side) =>
        Defender is { } d && (d == side || Relations.PostureOf(d, side) == SidePosture.Ally);
    /// <summary>Le move « Émerger » a été lancé (avant le premier impulse).</summary>
    public bool EmergenceResolved { get; set; }
    /// <summary>Plan en cours de chaque escadre (n° 728, 729).</summary>
    public Dictionary<SquadronId, Plans.PlanProgress> Plans { get; init; } = [];
    /// <summary>Option désactivée par défaut : la compétence Escadre limite le nombre d'étapes d'un plan (n° 741).</summary>
    public bool PlanStepLimit { get; init; }

    public SquadronState? SquadronOf(ShipState ship) =>
        Squadrons.FirstOrDefault(s => s.Id == ship.Squadron && s.Side == ship.Side);

    public ContactTable ContactsOf(SideId side)
    {
        // Une coalition partage la table de son chef de file (n° 1827) ; un camp seul garde la sienne.
        var key = Relations.CoalitionOf(side);
        if (!Contacts.TryGetValue(key, out var table)) Contacts[key] = table = new ContactTable();
        return table;
    }

    /// <summary>Copie profonde, pour les tests et les balayages.</summary>
    public BattleState Clone() => new()
    {
        Seed = Seed,
        Impulse = Impulse,
        MaxImpulses = MaxImpulses,
        Ships = Ships.Select(s => s.Clone()).ToList(),
        Contacts = Contacts.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
        Defender = Defender,
        Relations = Relations.Clone(),
        Losses = new SortedDictionary<(int Victim, int By), int>(Losses),
        EngagementsEnded = [.. EngagementsEnded],
        Swarms = [.. Swarms.Select(s => s.Clone())],
        NextSwarmId = NextSwarmId,
        Squadrons = [.. Squadrons.Select(s => s.Clone())],
        ExitPoints = [.. ExitPoints],
        ExitRadius = ExitRadius,
        ClutterPercent = ClutterPercent,
        Emergences = [.. Emergences],
        EmergenceResolved = EmergenceResolved,
        Plans = Plans.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
        PlanStepLimit = PlanStepLimit,
    };
}
