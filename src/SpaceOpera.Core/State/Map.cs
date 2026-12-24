namespace SpaceOpera.Core.State;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Constellation (n° 1674, 1831) : groupe d'étoiles à portée de plongée. Ses systèmes et ses embouchures de tunnel
/// sont placés sur sa propre grille stellaire, un par hexagone (n° 1271).
/// </summary>
public sealed record Constellation(string Id, string Name);

/// <summary>
/// Système stellaire, placé sur la grille de sa constellation. Tenu par une nation, c'est une province (n° 1797) ;
/// sans propriétaire, il est sauvage, à explorer et à coloniser (n° 1799, 1809).
/// </summary>
public sealed record StarSystem(string Id, string Name, string Constellation, Hex Hex)
{
    /// <summary>Nation qui tient le système, ou null s'il est sauvage. Change avec la colonisation.</summary>
    public string? Owner { get; set; }

    public bool IsWild => Owner is null;

    /// <summary>Étoile du système (n° 1844). Null tant que le système n'est ni écrit à la main ni tiré (n° 183).</summary>
    public StarKind? Star { get; set; }

    /// <summary>Éléments du système, du plus proche de l'étoile au plus lointain (n° 1845).</summary>
    public List<Body> Bodies { get; init; } = [];
}

/// <summary>Embouchure d'un tunnel : un hexagone stellaire d'une constellation, comme un système (n° 1271).</summary>
public readonly record struct TunnelMouth(string Constellation, Hex Hex);

/// <summary>
/// Tunnel (n° 1271, 1830) : lien entre deux embouchures de constellations différentes, seul passage à travers l'abysse
/// (n° 1270). <paramref name="Line"/> est la longueur de sa ligne en hexagones ; elle fixe la durée du saut, la même
/// pour tout vaisseau et toute technologie (n° 1399, 1830).
/// </summary>
public sealed record Tunnel(string Id, TunnelMouth A, TunnelMouth B, int Line)
{
    /// <summary>Hexagones de ligne parcourus par cycle de transit (n° 1399, valeur de départ).</summary>
    public const int LinePerCycle = 3;

    /// <summary>Durée du saut (n° 1399) : 1 cycle d'entrée, 1 de sortie, 1 de transit par tranche de 3 hexagones.</summary>
    public int JumpCycles => 2 + (Line + LinePerCycle - 1) / LinePerCycle;

    /// <summary>L'autre bout du tunnel, vu depuis une constellation ; null si le tunnel n'y débouche pas.</summary>
    public TunnelMouth? OtherEnd(string constellation) =>
        A.Constellation == constellation ? B : B.Constellation == constellation ? A : null;
}
