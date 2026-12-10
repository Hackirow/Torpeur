namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Trois valeurs de dégâts d'une arme ou d'un missile (n° 783) : perturbation des boucliers, pénétration de l'armure,
/// destruction de la coque (cases derrière le bouclier et l'armure).
/// </summary>
public readonly record struct DamageProfile(int ShieldDisruption, int Penetration, int HullDestruction)
{
    /// <summary>Penchant du profil : plus fort contre le bouclier, contre la coque, ou égal.</summary>
    public DamageLeaning Leaning =>
        ShieldDisruption > HullDestruction ? DamageLeaning.AntiShield
        : HullDestruction > ShieldDisruption ? DamageLeaning.AntiHull
        : DamageLeaning.Balanced;
}

public enum DamageLeaning { Balanced, AntiShield, AntiHull }

/// <summary>
/// Identité de base des familles d'armes (n° 779) : lanceurs à longue portée et dégâts égaux, canons à moyenne portée
/// plus forts contre les boucliers, rayons à courte portée plus forts contre la coque. Les archétypes de conception
/// peuvent s'en écarter (n° 782) : ce contrôle liste des écarts à examiner, pas des erreurs.
/// </summary>
public static class WeaponIdentity
{
    /// <summary>Penchant attendu de la famille ; null pour la torpille, arme de parasite hors du n° 779.</summary>
    public static DamageLeaning? ExpectedLeaning(WeaponFamily family) => family switch
    {
        WeaponFamily.Launcher => DamageLeaning.Balanced,
        WeaponFamily.Cannon => DamageLeaning.AntiShield,
        WeaponFamily.Ray => DamageLeaning.AntiHull,
        _ => null,
    };

    /// <summary>Rang de portée attendu (n° 779) : 0 lanceurs, 1 canons, 2 rayons ; null hors du n° 779.</summary>
    public static int? RangeRank(WeaponFamily family) => family switch
    {
        WeaponFamily.Launcher => 0,
        WeaponFamily.Cannon => 1,
        WeaponFamily.Ray => 2,
        _ => null,
    };

    /// <summary>Écarts au n° 779, triés par identifiant : penchant des dégâts, puis ordre des portées entre familles.</summary>
    public static IReadOnlyList<string> Deviations(IEnumerable<WeaponDef> weapons)
    {
        var list = weapons.Where(w => RangeRank(w.Family) is not null).OrderBy(w => w.Id, StringComparer.Ordinal).ToList();
        var result = new List<string>();
        foreach (var w in list)
            if (ExpectedLeaning(w.Family) is { } expected && w.Damage.Leaning != expected)
                result.Add($"{w.Id} : penchant {w.Damage.Leaning}, attendu {expected} pour {w.Family}");
        foreach (var w in list)
            foreach (var o in list)
                if (RangeRank(w.Family) < RangeRank(o.Family) && w.Range <= o.Range)
                    result.Add($"{w.Id} ({w.Family}, portée {w.Range:0}) ne porte pas plus loin que {o.Id} ({o.Family}, portée {o.Range:0})");
        return result;
    }
}
