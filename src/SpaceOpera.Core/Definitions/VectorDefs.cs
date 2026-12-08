namespace SpaceOpera.Core.Definitions;

/// <summary>Missile : vole en ligne droite à vitesse constante ; guidé, il se recale chaque round sur sa cible.</summary>
public sealed record MissileDef(
    string Id,
    int ModuleDamage,
    int ShieldDamage,
    int Penetration,
    double Speed,
    int EnduranceRounds,
    double Accuracy,
    double UnguidedFactor,
    int HitPoints,
    int Fuel,
    int Ammo);

/// <summary>
/// Parasite embarqué (n° 125, 295). Une place en baie par unité de <see cref="BaySlots"/>.
/// <see cref="ShotsPerSortie"/> borne les salves d'une sortie : le parasite rentre quand il n'en a plus.
/// </summary>
public sealed record ParasiteDef(
    string Id,
    ParasiteRole Role,
    int BaySlots,
    int HitPoints,
    double Acceleration,
    int EnduranceRounds,
    double Evasion,
    IReadOnlyList<string> WeaponIds,
    int Crew,
    int RearmRounds,
    int FuelPerSortie,
    int AmmoPerSortie,
    int ShotsPerSortie,
    int Points)
{
    /// <summary>Vitesse de croisière par round : accélération × 10 (Retenu CODE).</summary>
    public double Speed => Acceleration * 10;
}
