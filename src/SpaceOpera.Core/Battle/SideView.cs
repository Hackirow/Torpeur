namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Ce qu'un camp sait de la bataille : ses propres vaisseaux et escadres, sa table de contacts (n° 370),
/// les points de sortie et, pour le défenseur ou l'arrivant, la zone d'émersion (n° 372).
/// Les IA ne reçoivent que cette vue, jamais l'état vrai : joueur et IA suivent les mêmes règles.
/// </summary>
public sealed class SideView
{
    public required SideId Side { get; init; }
    public required int Round { get; init; }
    public required bool IsDefender { get; init; }
    public required IReadOnlyList<ShipState> OwnShips { get; init; }
    public required IReadOnlyList<SquadronState> Squadrons { get; init; }
    public required ContactTable Contacts { get; init; }
    /// <summary>Salves et essaims du camp en vol : il connaît ses propres sorties.</summary>
    public IReadOnlyList<SwarmState> OwnSwarms { get; init; } = [];
    public required IReadOnlyList<Vec2> ExitPoints { get; init; }
    public EmergenceZone? Emergence { get; init; }

    public static SideView Of(BattleState state, SideId side) => new()
    {
        Side = side,
        Round = state.Round,
        IsDefender = state.Defender == side,
        OwnShips = [.. state.Ships.Where(s => s.Side == side && s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value)],
        Squadrons = [.. state.Squadrons.Where(s => s.Side == side).OrderBy(s => s.Id.Value)],
        Contacts = state.ContactsOf(side).Clone(),
        OwnSwarms = [.. state.Swarms.Where(s => s.Side == side && s.Count > 0).OrderBy(s => s.Id.Value).Select(s => s.Clone())],
        ExitPoints = [.. state.ExitPoints],
        Emergence = state.Emergence is { } z && (state.Defender == side || z.Side == side) ? z : null,
    };
}
