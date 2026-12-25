namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Ce qu'un camp sait de la bataille : ses propres vaisseaux et escadres, sa table de contacts (n° 370),
/// les points de sortie et, pour le défenseur ou l'arrivant, la zone d'émersion (n° 372).
/// Les IA ne reçoivent que cette vue, jamais l'état vrai : joueur et IA suivent les mêmes règles.
/// La vue est une copie (n° 734) : la modifier ne change rien à la bataille.
/// </summary>
public sealed class SideView
{
    public required SideId Side { get; init; }
    public required int Impulse { get; init; }
    public required bool IsDefender { get; init; }
    public required IReadOnlyList<ShipState> OwnShips { get; init; }
    public required IReadOnlyList<SquadronState> Squadrons { get; init; }
    public required ContactTable Contacts { get; init; }
    /// <summary>Salves et essaims du camp en vol : il connaît ses propres sorties.</summary>
    public IReadOnlyList<SwarmState> OwnSwarms { get; init; } = [];
    public required IReadOnlyList<Vec2> ExitPoints { get; init; }
    public EmergenceZone? Emergence { get; init; }
    /// <summary>Zones d'émersion connues du camp : toutes s'il défend, sinon la sienne (n° 372, 1828).</summary>
    public IReadOnlyList<EmergenceZone> Emergences { get; init; } = [];
    /// <summary>
    /// Pistes que le camp ne peut pas viser (n° 1826) : alliés, et neutres hors feu libre. Retenu (CODE) : un camp
    /// connaît la posture d'un contact dès qu'il le détecte, comme le pavillon d'un navire en mer.
    /// </summary>
    public IReadOnlySet<int> Unengageable { get; init; } = new SortedSet<int>();
    /// <summary>La piste est-elle une cible permise ?</summary>
    public bool MayEngage(int trackId) => !Unengageable.Contains(trackId);
    /// <summary>Camps présents que le camp ne peut pas viser (n° 1826) : sert à écarter leur zone d'émersion.</summary>
    public IReadOnlySet<int> UnengageableSides { get; init; } = new SortedSet<int>();
    /// <summary>Le camp est-il une cible permise ?</summary>
    public bool MayEngageSide(SideId other) => other != Side && !UnengageableSides.Contains(other.Value);
    /// <summary>Plans en cours des escadres du camp (n° 728).</summary>
    public IReadOnlyDictionary<SquadronId, Plans.PlanProgress> Plans { get; init; } = new Dictionary<SquadronId, Plans.PlanProgress>();

    public static SideView Of(BattleState state, SideId side) => new()
    {
        Side = side,
        Impulse = state.Impulse,
        IsDefender = state.Defender == side,
        OwnShips = [.. state.Ships.Where(s => s.Side == side && s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value).Select(s => s.Clone())],
        Squadrons = [.. state.Squadrons.Where(s => s.Side == side).OrderBy(s => s.Id.Value).Select(s => s.Clone())],
        Contacts = state.ContactsOf(side).Clone(),
        Unengageable = UnengageableTracks(state, side),
        UnengageableSides = new SortedSet<int>(state.Ships.Select(s => s.Side).Concat(state.Emergences.Select(z => z.Side)).Distinct()
            .Where(t => t != side && !state.Relations.MayFire(side, t)).Select(t => t.Value)),
        OwnSwarms = [.. state.Swarms.Where(s => s.Side == side && s.Count > 0).OrderBy(s => s.Id.Value).Select(s => s.Clone())],
        ExitPoints = [.. state.ExitPoints],
        Emergence = state.Emergences.FirstOrDefault(z => state.IsDefending(side) || z.Side == side),
        Emergences = [.. state.Emergences.Where(z => state.IsDefending(side) || z.Side == side)],
        Plans = state.Plans.Where(kv => state.Squadrons.Any(q => q.Id == kv.Key && q.Side == side))
            .OrderBy(kv => kv.Key.Value).ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
    };

    private static SideId? ShipSide(BattleState state, int trackId) =>
        state.Ships.FirstOrDefault(s => s.Id.Value == trackId)?.Side;

    private static SortedSet<int> UnengageableTracks(BattleState state, SideId side) =>
        [.. state.ContactsOf(side).Tracks.Where(c => ShipSide(state, c.TrackId) is { } t && !state.Relations.MayFire(side, t)).Select(c => c.TrackId)];
}
