namespace SpaceOpera.Core.Ground;

/// <summary>Percée d'une formation (n° 528, 533).</summary>
public static class Breakthrough
{
    /// <summary>Part minimale (en %) de compagnies au front sous laquelle la formation est percée (n° 533).</summary>
    public const int MinFrontPercent = 25;

    /// <summary>
    /// L'attaquant atteint l'arrière quand sa Manœuvre dépasse celle du défenseur,
    /// ou quand le front adverse tient moins d'un quart des compagnies de l'unité.
    /// </summary>
    public static bool ReachesRear(int attackerManeuver, int defenderManeuver, IReadOnlyCollection<Company> defenderCompanies)
    {
        if (attackerManeuver > defenderManeuver) return true;
        if (defenderCompanies.Count == 0) return false;
        int front = defenderCompanies.Count(c => c.Position == CompanyPosition.Front);
        return front * 100 < MinFrontPercent * defenderCompanies.Count;
    }
}
