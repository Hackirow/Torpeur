namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Horloge universelle (n° 1219 à 1222) : temps décimal, sans rythme solaire ni terrien. L'impulse est le pas du combat
/// (elle remplace le round) ; le tour de jeu dure un shift par défaut.
/// </summary>
public static class UniversalClock
{
    public const int ImpulsesPerStep = 100;
    public const int StepsPerCycle = 20;
    public const int ImpulsesPerCycle = ImpulsesPerStep * StepsPerCycle;
    public const int CyclesPerShift = 10;
    public const int ShiftsPerPhase = 4;
    public const int PhasesPerEpoch = 10;
}
