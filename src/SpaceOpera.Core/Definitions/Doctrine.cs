namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Doctrine d'un empire (doctrines.json) : priorité énergétique, part de tirs réservée à l'interception,
/// risque accepté (pertes en % des points engagés avant rupture) et posture par défaut. Valeurs de départ.
/// <see cref="ParasiteEchelons"/> : capacité de chaque rang de parasites (n° 710, JB : technologie ou doctrine) ;
/// les seuils par défaut s'appliquent quand la doctrine n'en donne pas.
/// </summary>
public sealed record Doctrine(
    string Id,
    IReadOnlyList<EnergyUse> EnergyPriority,
    int InterceptSharePercent,
    int RiskAcceptedPercent,
    Posture Posture,
    ParasiteEchelons? ParasiteEchelons = null)
{
    /// <summary>Plans types de la doctrine (n° 455, 728), par identifiant dans plans.json.</summary>
    public IReadOnlyList<string> PlanTypes { get; init; } = [];

    /// <summary>
    /// Rythme de tir des rayons à charge (n° 929) : un rayon tire quand sa charge atteint ce pourcentage de son
    /// accumulation. 100 = attendre la pleine charge (frappe forte, rare), bas = tirer chaque round, faible.
    /// 100 par défaut (Retenu CODE).
    /// </summary>
    public int RayFirePercent { get; init; } = 100;

    public static readonly IReadOnlyList<EnergyUse> DefaultEnergyPriority =
    [
        EnergyUse.Thrust, EnergyUse.Weapons, EnergyUse.Shields, EnergyUse.Sensors,
        EnergyUse.Jammers, EnergyUse.FireControl, EnergyUse.Bays, EnergyUse.DamageControl,
    ];

    public static readonly Doctrine Standard = new("standard", DefaultEnergyPriority, 24, 55, Posture.Balanced);
}
