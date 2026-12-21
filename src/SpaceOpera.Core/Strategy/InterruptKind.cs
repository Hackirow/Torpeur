namespace SpaceOpera.Core.Strategy;

/// <summary>
/// Type d'interruption du tour stratégique (n° 1550). La liste reste ouverte : un domaine (Économie…) déclare ses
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

    /// <summary>Les types du n° 1550, dans l'ordre de la décision.</summary>
    public static IReadOnlyList<InterruptKind> Decided { get; } = [Contact, Battle, Arrival, Shortage, Progress, Character, Diplomacy, Unrest];

    public override string ToString() => Id;
}

/// <summary>Une interruption levée pendant un cycle : son type, le cycle, et l'objet qu'elle concerne.</summary>
public readonly record struct Interrupt(InterruptKind Kind, long Cycle, int Subject, string Detail = "");
