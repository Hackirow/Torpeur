namespace SpaceOpera.Core.Generation;

using SpaceOpera.Core.State;

/// <summary>
/// Ce qu'un corps vaut pour qui s'y installe (n° 1848, 1849) : habitabilité et fertilité de ses districts, qualité,
/// soleil et vent. Rien n'est tiré ni stocké : tout se calcule depuis le corps, son étoile et les règles.
/// </summary>
public static class BodyValues
{
    /// <summary>
    /// Habitabilité d'un district, de 0 à 100 : valeur du biome, correction de l'étoile, zone, atmosphère, moins la
    /// moitié de l'écart de gravité à 50 (n° 1848).
    /// </summary>
    public static int Habitability(Body body, StarDef star, Biome biome, GenerationRules rules)
    {
        var c = rules.Districts;
        int value = rules.Biome(biome).Habitability + star.Habitability
            + (body.Zone == OrbitZone.Temperate ? c.TemperateZone : c.OtherZone)
            + (body.Atmosphere ? 0 : c.NoAtmosphere)
            - Math.Abs(body.Gravity - 50) / c.GravityDivisor;
        return Math.Clamp(value, 0, 100);
    }

    /// <summary>Fertilité d'un district, de 0 à 100 : valeur du biome plus la correction de l'étoile ; 0 sans atmosphère (n° 1848).</summary>
    public static int Fertility(Body body, StarDef star, Biome biome, GenerationRules rules) =>
        body.Atmosphere ? Math.Clamp(rules.Biome(biome).Fertility + star.Fertility, 0, 100) : 0;

    /// <summary>
    /// Qualité d'un corps : moyenne de l'habitabilité de ses seuls districts de terre, pondérée par la part de chaque
    /// biome ; l'eau n'y compte pas (n° 1848). Un corps sans terre vaut 0.
    /// </summary>
    public static int Quality(Body body, StarDef star, GenerationRules rules)
    {
        var land = body.Biomes.Where(b => b.Biome != Biome.Water).ToList();
        int total = land.Sum(b => b.Share);
        return total == 0 ? 0 : land.Sum(b => b.Share * Habitability(body, star, b.Biome, rules)) / total;
    }

    /// <summary>Indice de soleil, de 0 à 100 : la zone, plus la correction de l'étoile (n° 1849).</summary>
    public static int Sun(Body body, StarDef star, GenerationRules rules)
    {
        var c = rules.Climate;
        int zone = body.Zone switch { OrbitZone.Hot => c.SunHot, OrbitZone.Temperate => c.SunTemperate, _ => c.SunCold };
        return Math.Clamp(zone + star.Sun, 0, 100);
    }

    /// <summary>Indice de vent : la gravité s'il y a une atmosphère, 0 sinon (n° 1849). Le terrain ouvert se jugera au district.</summary>
    public static int Wind(Body body) => body.Atmosphere ? body.Gravity : 0;

    /// <summary>Part d'un indice dans MOD, en % : chaque point d'écart à 50 vaut 2 % (n° 1849).</summary>
    public static int ModOf(int index, GenerationRules rules) => (index - 50) * rules.Climate.ModPerPoint;
}
