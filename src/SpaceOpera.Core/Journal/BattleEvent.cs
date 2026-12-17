namespace SpaceOpera.Core.Journal;

public readonly record struct EventId(long Value);

/// <summary>
/// Événement du journal. <see cref="Cause"/> chaîne l'événement à celui qui l'a provoqué,
/// pour remonter aux causes dominantes et ouvrir le rejeu au bon impulse (n° 315).
/// </summary>
public sealed record BattleEvent(
    EventId Id,
    int Impulse,
    string Phase,
    string Type,
    int Source,
    int Target,
    EventId? Cause,
    IReadOnlyList<double> Values);
