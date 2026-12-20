namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Progression technologique (n° 1437) : niveaux 0 (base) à 20 (n° 1431). Une capacité vaut base × (1 + 0,05 × niveau),
/// un coût base ÷ (1 + 0,05 × niveau). Valeurs de départ. Aucun module ne porte encore de niveau : la formule attend
/// les technologies.
/// </summary>
public static class TechProgression
{
    public const int MinLevel = 0, MaxLevel = 20;
    /// <summary>Gain par niveau, en centièmes (5 %).</summary>
    public const int PercentPerLevel = 5;

    private static double Factor(int level)
    {
        if (level is < MinLevel or > MaxLevel)
            throw new ArgumentOutOfRangeException(nameof(level), level, $"niveau hors de {MinLevel} à {MaxLevel}");
        return 1 + PercentPerLevel * level / 100.0;
    }

    public static double Capacity(double baseValue, int level) => baseValue * Factor(level);

    public static double Cost(double baseValue, int level) => baseValue / Factor(level);
}
