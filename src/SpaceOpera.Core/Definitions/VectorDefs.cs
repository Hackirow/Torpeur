namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Missile : vole en ligne droite à vitesse constante ; guidé, il se recale chaque impulse sur sa cible.
/// Il ne consomme que l'ordonnance (n° 723). Trois valeurs de dégâts comme une arme (n° 783).
/// </summary>
public sealed record MissileDef(
    string Id,
    int ShieldDisruption,
    int Penetration,
    int HullDestruction,
    double Speed,
    int EnduranceImpulses,
    double Accuracy,
    double UnguidedFactor,
    int HitPoints,
    int Ordnance);

/// <summary>
/// Parasite embarqué (n° 125, 295). Une place en baie par unité de <see cref="BaySlots"/>.
/// <see cref="ShotsPerSortie"/> borne les salves d'une sortie : le parasite rentre quand il n'en a plus.
/// <see cref="Sensors"/> : force de senseurs de chaque unité, comme un module senseur (parasite de reconnaissance, n° 655).
/// </summary>
public sealed record ParasiteDef(
    string Id,
    ParasiteRole Role,
    int BaySlots,
    int HitPoints,
    double Acceleration,
    int EnduranceImpulses,
    double Evasion,
    IReadOnlyList<string> WeaponIds,
    int Crew,
    int RearmImpulses,
    int FuelPerSortie,
    int AmmoPerSortie,
    int ShotsPerSortie,
    int Points,
    double Sensors = 0)
{
    /// <summary>Vitesse de croisière par impulse : accélération × 10 (Retenu CODE).</summary>
    public double Speed => Acceleration * 10;

    /// <summary>Rayon de frappe : la moitié de la distance que l'endurance permet, pour l'aller et le retour (n° 655).</summary>
    public double StrikeRadius => Speed * EnduranceImpulses / 2;
}
