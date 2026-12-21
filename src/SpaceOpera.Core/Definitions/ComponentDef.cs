namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Effet typé d'un module. Un module n'a qu'un encombrement et une liste d'effets :
/// la plateforme reste la brique unique (vaisseau, station, plus tard planète).
/// <see cref="Energy"/> est la demande par impulse quand l'effet fonctionne.
/// </summary>
public abstract record ComponentEffect(int Energy = 0);

public sealed record EnergyProduction(int Amount) : ComponentEffect;
public sealed record Thrust(int Amount, int Energy) : ComponentEffect(Energy);
public sealed record Shield(int Stock, int Regen, int Energy) : ComponentEffect(Energy);
/// <summary>
/// Taille d'arc d'un module, en faces d'hexagone, de 0 (non concerné) à 6 (omnidirectionnel) (n° 1405) : une valeur
/// quand le module est monté dans l'axe (proue, poupe, cœur ; chasse ou retraite), une autre sur un flanc.
/// </summary>
public sealed record ArcSize(int Axis, int Flank)
{
    public int Of(bool flank) => Math.Clamp(flank ? Flank : Axis, 0, 6);
}

/// <summary><see cref="Arc"/> : arc du senseur (n° 1405, 1406) ; sans valeur, l'arc de départ <see cref="ArcSizes.Sensor"/>.</summary>
public sealed record Sensor(double Strength, int Energy, ArcSize? Arc = null) : ComponentEffect(Energy);
public sealed record Jammer(double Evasion, int Energy) : ComponentEffect(Energy);
/// <summary><see cref="Links"/> : missiles en vol que le lanceur guide, une liaison par missile (n° 911, 917, 918) ; 0 pour les autres armes.</summary>
/// <see cref="Arc"/> : arc de l'arme (n° 1405) ; sans valeur, l'arc de départ de sa famille (<see cref="ArcSizes.Of"/>).
public sealed record WeaponMount(string WeaponId, int Energy, int Links = 0, ArcSize? Arc = null) : ComponentEffect(Energy);

/// <summary>
/// Arcs de départ (n° 1405, valeurs reprises du n° 1360, à équilibrer) : canon et rayon 1 face dans l'axe, 2 sur un
/// flanc ; senseur 3 faces partout. Lanceur (n° 1692) : 3 faces dans l'axe, mais un lanceur de flanc ne couvre que
/// les 2 faces de son flanc, pour que la barre en T prive aussi l'adversaire de ses salves de flanc.
/// </summary>
public static class ArcSizes
{
    public static readonly ArcSize Direct = new(1, 2);
    public static readonly ArcSize Wide = new(3, 3);
    public static readonly ArcSize Launcher = new(3, 2);
    public static readonly ArcSize Sensor = Wide;

    public static ArcSize Of(WeaponFamily family) => family == WeaponFamily.Launcher ? Launcher : Direct;
}
/// <summary>
/// Baie ou hangar (n° 987, synonymes) : <see cref="Slots"/> places de parasite, <see cref="Throughput"/> places traitées
/// par impulse (entrée, sortie, réarmement ; 2 par emplacement, n° 993).
/// </summary>
public sealed record Bay(int Slots, int Energy, int Throughput = Bay.DefaultThroughput) : ComponentEffect(Energy)
{
    public const int DefaultThroughput = 2;
}
/// <summary>
/// Tour (n° 949, 988, 1009) : <see cref="Operations"/> parasites qui entrent ou sortent en un impulse, <see cref="Supervised"/>
/// parasites encadrés à la fois (inerte en bataille tant qu'aucune règle ne le chiffre).
/// </summary>
public sealed record FlightControl(int Operations, int Supervised, int Energy) : ComponentEffect(Energy);
public sealed record Command(int CrewCapacity, int Energy) : ComponentEffect(Energy);
public sealed record DamageControl(int ImpulsesPerRepair, int Energy) : ComponentEffect(Energy);
/// <summary>
/// Atelier revu (n° 1040, 1041, 1045) : <see cref="Upkeep"/> modules suivis (entretien, hors bataille), cadence en
/// centièmes de case par impulse, consommation en centièmes de pièce par case. <see cref="Heavy"/> : réparation lourde,
/// qui refait aussi un module dont toutes les cases sont touchées ; un module qui a explosé reste pour le chantier.
/// </summary>
public sealed record Workshop(int Upkeep, int CellsPercent, int KitsPercent, bool Heavy, int Energy = 0) : ComponentEffect(Energy);
public sealed record Infirmary(int Energy) : ComponentEffect(Energy);
public sealed record HyperDrive(double MaxMass, int Energy) : ComponentEffect(Energy);
/// <summary>
/// Moteur de station (n° 756), obligatoire au cœur : tient l'orbite, positionne la station et la fait tourner par quarts
/// de tour (n° 758). Durée d'un sixième de tour = masse ÷ puissance, arrondie à l'impulse supérieur.
/// </summary>
public sealed record StationDrive(int Power, int Energy) : ComponentEffect(Energy);
public sealed record Storage(StockKind Kind, int Capacity) : ComponentEffect;
/// <summary>Couchettes : autonomie stratégique, inertes en tranche 1 (n° 109).</summary>
public sealed record Quarters(int Beds) : ComponentEffect;

public sealed record ComponentDef(
    string Id,
    int Volume,
    double Mass,
    int Crew,
    int Points,
    bool Volatile,
    IReadOnlyList<ComponentEffect> Effects,
    int Redundancy = 0)
{
    // Redundancy : cases que le module peut perdre en restant nominal (n° 1053, protection à la conception).

    /// <summary>Positions de la dimension protection (n° 1058) : part des cases en redondance ; coût encore à fixer.</summary>
    public static readonly IReadOnlyList<int> ProtectionPercents = [0, 25, 50, 75, 100];

    /// <summary>Protection par défaut : 0 %, tant que son coût n'est pas fixé (Retenu CODE).</summary>
    public const int DefaultProtectionPercent = 0;

    /// <summary>Redondance d'un module de <paramref name="volume"/> cases protégé à <paramref name="percent"/> %, arrondie à l'inférieur.</summary>
    public static int RedundancyOf(int volume, int percent = DefaultProtectionPercent) => volume * percent / 100;
    public IEnumerable<T> EffectsOf<T>() where T : ComponentEffect => Effects.OfType<T>();
    public int EnergyDemand => Effects.Sum(e => e.Energy);
}
