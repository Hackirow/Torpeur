namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;


/// <summary>Une ligne de la table de contacts d'un camp (n° 370).</summary>
public sealed class Contact
{
    /// <summary>Piste : l'identifiant du vaisseau suivi, jamais montré tel quel au joueur (Retenu CODE).</summary>
    public required int TrackId { get; init; }
    /// <summary>Meilleur niveau obtenu cette impulse par un vaisseau du camp ; None si la piste n'est pas revue.</summary>
    public ContactLevel Level { get; set; }
    /// <summary>Meilleur niveau jamais atteint : ce qui est appris (catégorie, modèle) reste acquis.</summary>
    public ContactLevel BestLevel { get; set; }
    public Vec2 LastPosition { get; set; }
    public Vec2 LastVelocity { get; set; }
    public int LastSeenImpulse { get; set; }
    public double? EstimatedMass { get; set; }
    public HullCategory? Hull { get; set; }
    public string? DesignId { get; set; }

    /// <summary>Non revu cette impulse : fantôme à sa dernière position connue, icône creuse (n° 405).</summary>
    public bool IsGhost(int impulse) => LastSeenImpulse < impulse;

    public Contact Clone() => (Contact)MemberwiseClone();
}

public sealed class ContactTable
{
    private readonly SortedDictionary<int, Contact> _tracks = [];

    public IReadOnlyCollection<Contact> Tracks => _tracks.Values;
    public Contact? Find(int trackId) => _tracks.GetValueOrDefault(trackId);

    internal Contact GetOrAdd(int trackId)
    {
        if (!_tracks.TryGetValue(trackId, out var c)) _tracks[trackId] = c = new Contact { TrackId = trackId };
        return c;
    }

    public ContactTable Clone()
    {
        var copy = new ContactTable();
        foreach (var (id, c) in _tracks) copy._tracks[id] = c.Clone();
        return copy;
    }
}
