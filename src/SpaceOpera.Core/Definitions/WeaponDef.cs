namespace SpaceOpera.Core.Definitions;


/// <summary>
/// Arme (n° 289, 292). Les canons perdent en précision avec la distance, les rayons perdent en dégâts.
/// Valeurs de départ, à équilibrer par les duels.
/// </summary>
public sealed record WeaponDef(
    string Id,
    WeaponFamily Family,
    int ModuleDamage,
    int ShieldDamage,
    int Penetration,
    double Range,
    double Accuracy,
    double Falloff,
    int AmmoPerShot,
    int ShotsPerRound,
    int RoundsBetweenSalvos,
    bool CanIntercept,
    string? MissileId = null)
{
    public bool IsDirect => Family is WeaponFamily.Cannon or WeaponFamily.Ray;
}
