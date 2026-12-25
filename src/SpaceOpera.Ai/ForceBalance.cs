namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Rapport de forces perçu, sur 100 (50 = forces égales), Retenu (IA) : (feu × résistance) des siens, pesés par leurs
/// jauges d'état (n° 764), contre celui de l'adversaire, lu sur une fiche estimée avec sa marge d'erreur (n° 769).
/// La même mesure sert en bataille (<see cref="NationAi"/>) et sur la carte (<see cref="StrategicMind"/>, n° 1927).
/// </summary>
public static class ForceBalance
{
    /// <param name="bias">+1 : l'adversaire est jugé sur la borne haute de sa marge ; −1 : sur la borne basse ; 0 : au milieu (n° 771).</param>
    public static int Advantage(IReadOnlyList<(ClassProfile Profile, Readiness State)> mine,
        IReadOnlyList<(ClassProfile Profile, int Margin)> theirs, double bias)
    {
        if (theirs.Count == 0) return 50;
        if (mine.Count == 0) return 0;
        double ownFire = mine.Sum(m => theirs.Average(t => FireAgainst(m.Profile, t.Profile.Hull)) * m.State.Offense / 100.0);
        double ownResistance = mine.Sum(m => m.Profile.Resistance * m.State.Defense / 100.0);
        double theirFire = theirs.Sum(t => mine.Average(m => FireAgainst(t.Profile, m.Profile.Hull)) * (1 + bias * t.Margin / 100.0));
        double theirResistance = theirs.Sum(t => t.Profile.Resistance * (1 + bias * t.Margin / 100.0));

        double ownStrength = ownFire * ownResistance, theirStrength = theirFire * theirResistance;
        return ownStrength + theirStrength <= 0 ? 50 : (int)Math.Round(100 * ownStrength / (ownStrength + theirStrength));
    }

    private static int FireAgainst(ClassProfile shooter, HullCategory target) => target switch
    {
        HullCategory.Patrol => shooter.FireVsPatrol,
        HullCategory.Escort => shooter.FireVsEscort,
        HullCategory.Fighter or HullCategory.Bomber or HullCategory.Shuttle => shooter.FireVsParasites,
        _ => shooter.FireVsCruiser,
    };
}
