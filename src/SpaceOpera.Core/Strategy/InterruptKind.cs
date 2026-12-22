namespace SpaceOpera.Core.Strategy;

/// <summary>
/// Type d'interruption du tour stratégique (n° 1550, 1551). La liste reste ouverte : un domaine (Économie…) déclare ses
/// propres types par un identifiant stable, sans toucher au moteur.
/// </summary>
public readonly record struct InterruptKind(string Id)
{
    public static readonly InterruptKind Contact = new("contact");
    public static readonly InterruptKind Battle = new("battle");
    /// <summary>Arrivée d'une force ou d'un convoi.</summary>
    public static readonly InterruptKind Arrival = new("arrival");
    /// <summary>Pénurie : ressource, énergie ou Gestion.</summary>
    public static readonly InterruptKind Shortage = new("shortage");
    /// <summary>Niveau atteint ou modèle conçu.</summary>
    public static readonly InterruptKind Progress = new("progress");
    /// <summary>Mort, blessure, poste à pourvoir.</summary>
    public static readonly InterruptKind Character = new("character");
    public static readonly InterruptKind Diplomacy = new("diplomacy");
    /// <summary>Troubles ou révolte.</summary>
    public static readonly InterruptKind Unrest = new("unrest");

    // Arrêts économiques (n° 1551) : inertes tant que les règles économiques ne sont pas branchées.

    /// <summary>Mesure commerciale prise contre soi : embargo, blocus, douane, lettre de marque.</summary>
    public static readonly InterruptKind TradeMeasure = new("trade-measure");
    /// <summary>Dépendance au-delà de 50 sur une grandeur, si le renseignement la voit.</summary>
    public static readonly InterruptKind Dependency = new("dependency");
    /// <summary>Gisement épuisé.</summary>
    public static readonly InterruptKind Depletion = new("depletion");
    /// <summary>Budget de l'État dans le rouge, ou échéance de crédit entre États.</summary>
    public static readonly InterruptKind Budget = new("budget");
    /// <summary>Flambée des prix au-delà d'un seuil réglé par TEST.</summary>
    public static readonly InterruptKind PriceSpike = new("price-spike");

    /// <summary>Les types actés (n° 1550 puis 1551), dans l'ordre des décisions.</summary>
    public static IReadOnlyList<InterruptKind> Decided { get; } =
        [Contact, Battle, Arrival, Shortage, Progress, Character, Diplomacy, Unrest, TradeMeasure, Dependency, Depletion, Budget, PriceSpike];

    public override string ToString() => Id;
}

/// <summary>
/// Une interruption levée pendant un cycle : son type, le cycle, l'objet qu'elle concerne et, si elle a lieu quelque
/// part, le lieu (identifiant de système), qui sert à fusionner les scènes d'un même lieu (n° 1807).
/// </summary>
public readonly record struct Interrupt(InterruptKind Kind, long Cycle, int Subject, string Detail = "", string? Place = null);
