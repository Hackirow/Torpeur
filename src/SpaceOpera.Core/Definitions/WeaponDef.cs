namespace SpaceOpera.Core.Definitions;


/// <summary>
/// Arme (n° 289, 292). Les canons perdent en précision avec la distance, les rayons perdent en dégâts.
/// Trois valeurs de dégâts (n° 783) : <see cref="ShieldDisruption"/> contre le bouclier, <see cref="Penetration"/>
/// contre l'armure, <see cref="HullDestruction"/> contre les cases derrière le bouclier et l'armure.
/// Valeurs de départ, à équilibrer par les duels et la revue des modules.
/// </summary>
public sealed record WeaponDef(
    string Id,
    WeaponFamily Family,
    int ShieldDisruption,
    int Penetration,
    int HullDestruction,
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
    /// <summary>Arme portée par un parasite ou tirée à bout portant (torpille).</summary>
    public bool IsShortRange => Family == WeaponFamily.Torpedo;
    public DamageProfile Damage => new(ShieldDisruption, Penetration, HullDestruction);
}
