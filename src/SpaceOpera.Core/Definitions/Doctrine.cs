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
    public static readonly IReadOnlyList<EnergyUse> DefaultEnergyPriority =
    [
        EnergyUse.Thrust, EnergyUse.Weapons, EnergyUse.Shields, EnergyUse.Sensors,
        EnergyUse.Jammers, EnergyUse.FireControl, EnergyUse.Bays, EnergyUse.DamageControl,
    ];

    public static readonly Doctrine Standard = new("standard", DefaultEnergyPriority, 24, 55, Posture.Balanced);
}
