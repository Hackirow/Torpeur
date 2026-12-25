namespace SpaceOpera.Core.State;

/// <summary>Les huit traités de la V1 (n° 1747).</summary>
public enum TreatyKind { NonAggression, Passage, Trade, LendLease, DefensiveAlliance, Alliance, Truce, Peace }

/// <summary>
/// Acte gardé en mémoire entre deux nations (n° 1744) : traité tenu ou rompu, incident, guerre commune, espionnage
/// découvert. Sa valeur, de ±5 à ±20 au départ, s'efface d'un point par phase.
/// </summary>
public sealed class MemoryAct
{
    /// <summary>Nature de l'acte, en identifiant stable (« treaty-broken », « incident »…).</summary>
    public required string Kind { get; init; }
    /// <summary>Cycle où l'acte a eu lieu.</summary>
    public long Cycle { get; init; }
    /// <summary>Ce que l'acte pèse encore dans la relation.</summary>
    public int Value { get; set; }
}

/// <summary>
/// Relation entre deux nations (n° 1744) : la mémoire de leurs actes et les traités en vigueur. Le score ne s'écrit
/// pas : il se recalcule depuis les positions des deux nations et cette mémoire.
/// </summary>
public sealed class Relation
{
    public required string A { get; init; }
    public required string B { get; init; }
    public List<MemoryAct> Memory { get; init; } = [];
    public List<TreatyKind> Treaties { get; init; } = [];
    /// <summary>
    /// Les deux nations sont en guerre : leurs forces sont ennemies en bataille (n° 1826). C'est un état, écrit dans
    /// la situation ; la déclaration de guerre et la paix restent à coder d'après la page GUE.
    /// </summary>
    public bool War { get; set; }

    public bool Links(string a, string b) => (A == a && B == b) || (A == b && B == a);
}
