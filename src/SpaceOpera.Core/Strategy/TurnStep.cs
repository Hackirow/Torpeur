namespace SpaceOpera.Core.Strategy;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Pas de décision du tour stratégique (n° 1541) : le jeu calcule tout par cycle, seul l'intervalle entre deux
/// décisions du joueur change selon le contexte, à la manière d'Aurora. La valeur est la durée en cycles.
/// </summary>
public enum TurnStep
{
    Cycle = 1,
    Shift = UniversalClock.CyclesPerShift,
    Phase = UniversalClock.CyclesPerShift * UniversalClock.ShiftsPerPhase,
}
