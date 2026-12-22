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
    int ShotsPerImpulse,
    int ImpulsesBetweenSalvos,
    bool CanIntercept,
    string? MissileId = null,
    RayCharge? Charge = null,
    int Calibre = 0)
{
    /// <summary>Petit rayon (calibre 1, n° 779, 782, 1703) : il tire d'abord sur les salves et essaims à portée, puis sur
    /// les vaisseaux. Le calibre vient de la taille du modèle (0 = inconnu, arme du catalogue).</summary>
    public bool IsAntiThreatRay => IsCharged && Calibre == 1;
    /// <summary>Rayon à charge (n° 925-929) : il charge chaque impulse et vide sa charge en un tir.</summary>
    public bool IsCharged => Family == WeaponFamily.Ray && Charge is not null;
    public bool IsDirect => Family is WeaponFamily.Cannon or WeaponFamily.Ray;
    /// <summary>Arme portée par un parasite ou tirée à bout portant (torpille).</summary>
    public bool IsShortRange => Family == WeaponFamily.Torpedo;
    public DamageProfile Damage => new(ShieldDisruption, Penetration, HullDestruction);
}

/// <summary>
/// Charge d'un rayon (n° 925, 927) : chaque impulse servi, il ajoute <see cref="Transformation"/> à sa charge sans dépasser
/// <see cref="Accumulation"/> ; l'énergie (Transformation × Consommation) est la demande du module. Au tir, il vide toute sa
/// charge : dégâts = charge × atténuation × valeurs par unité de charge de l'arme (n° 928).
/// </summary>
public sealed record RayCharge(int Accumulation, int Transformation);
