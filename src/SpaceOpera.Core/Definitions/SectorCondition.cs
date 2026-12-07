namespace SpaceOpera.Core.Definitions;

/// <summary>État d'un secteur sur la fiche vaisseau (n° 549, 551), lu sur ses cases.</summary>
public enum SectorCondition
{
    /// <summary>Vert : aucune case détruite.</summary>
    Intact,
    /// <summary>Orange : des cases détruites, moins de la moitié.</summary>
    Damaged,
    /// <summary>Rouge : la moitié des cases ou plus.</summary>
    Critical,
    /// <summary>Noir : toutes les cases détruites.</summary>
    Destroyed,
}

/// <summary>Seuils de l'état d'un secteur, en pourcentage entier (n° 551, 590). Valeur de départ 50 %, à équilibrer.</summary>
public sealed record SectorConditionRule(int CriticalFromPercent = 50)
{
    public SectorCondition Of(int destroyedCells, int totalCells)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(destroyedCells);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(destroyedCells, totalCells);
        if (totalCells == 0 || destroyedCells == totalCells) return totalCells == 0 ? SectorCondition.Intact : SectorCondition.Destroyed;
        if (destroyedCells == 0) return SectorCondition.Intact;
        return destroyedCells * 100 >= CriticalFromPercent * totalCells ? SectorCondition.Critical : SectorCondition.Damaged;
    }
}
