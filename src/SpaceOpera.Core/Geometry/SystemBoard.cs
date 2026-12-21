namespace SpaceOpera.Core.Geometry;

/// <summary>
/// Plateau d'un système (n° 1382, 1389, 1390) : un grand hexagone à sommet en haut, fait de cases à sommet en haut,
/// la même orientation qu'à toutes les échelles. On garde les cases dont la projection sur les axes 0°, 60° et 120°
/// ne dépasse pas A largeurs de case. Ses six arêtes, crénelées, regardent les six voisins galactiques : chaque arête
/// entière est une porte, et une case de coin appartient aux deux portes qu'elle joint. Ce plateau est celui de la
/// carte du système ; l'étendue de la grille de bataille dépend, elle, des portées d'engagement (n° 1387).
/// </summary>
public sealed class SystemBoard
{
    /// <summary>Deux fois A, pour rester en entiers : A = 7,5 largeurs de case (n° 1390, valeur à équilibrer).</summary>
    public const int DefaultLimit = 15;

    /// <summary>
    /// Unité universelle de distance (n° 1679, 1680) : la case de bataille (1/60 de seconde-lumière, n° 1363). Une case du
    /// plateau du système vaut 500 cases de bataille ; c'est la seule conversion (galaxie et constellation restent en
    /// hexagones). Un système de 17 cases mesure 8 500 cases ; la zone de bataille, environ 1 500.
    /// </summary>
    public const int BattleCellsPerCell = 500;

    /// <summary>Distance en cases de bataille entre deux cases du plateau.</summary>
    public static int BattleDistance(Hex a, Hex b) => a.DistanceTo(b) * BattleCellsPerCell;

    /// <summary>Plus grande distance entre deux cases du plateau, en cases du plateau.</summary>
    public int Diameter => Cells.Max(a => Cells.Max(a.DistanceTo));

    private readonly IReadOnlyList<Hex>[] gates;

    public SystemBoard(int limit = DefaultLimit)
    {
        if (limit < 1) throw new ArgumentOutOfRangeException(nameof(limit));
        Limit = limit;
        var cells = new List<Hex>();
        for (int r = -limit; r <= limit; r++)
            for (int q = -limit; q <= limit; q++)
                if (Contains(new Hex(q, r))) cells.Add(new Hex(q, r));
        Cells = cells;
        gates = new IReadOnlyList<Hex>[Hex.Faces];
        for (int face = 0; face < Hex.Faces; face++)
        {
            int f = face;
            gates[face] = [.. cells.Where(c => OnEdge(c, f))
                .OrderBy(c => Score(c, f + 1) - Score(c, f - 1)).ThenBy(c => c.R).ThenBy(c => c.Q)];
        }
    }

    /// <summary>Deux fois la demi-largeur du plateau, en largeurs de case.</summary>
    public int Limit { get; }

    /// <summary>Toutes les cases, rangée par rangée du haut vers le bas, de gauche à droite : ordre fixe (déterminisme).</summary>
    public IReadOnlyList<Hex> Cells { get; }

    /// <summary>
    /// Deux fois la projection du centre de la case sur l'axe de la face, en largeurs de case : 0 nord-est q − r,
    /// 1 est 2q + r, 2 sud-est q + 2r, et leurs opposés pour 3, 4 et 5. Calcul entier.
    /// </summary>
    public static int Score(Hex cell, int face) => Hex.NormalizeFace(face) switch
    {
        0 => cell.Q - cell.R,
        1 => 2 * cell.Q + cell.R,
        2 => cell.Q + 2 * cell.R,
        3 => cell.R - cell.Q,
        4 => -2 * cell.Q - cell.R,
        _ => -cell.Q - 2 * cell.R,
    };

    public bool Contains(Hex cell) =>
        Math.Abs(Score(cell, 0)) <= Limit && Math.Abs(Score(cell, 1)) <= Limit && Math.Abs(Score(cell, 2)) <= Limit;

    /// <summary>Case du pourtour : il lui manque au moins un voisin.</summary>
    public bool IsRim(Hex cell) => Contains(cell) && cell.Neighbors().Any(n => !Contains(n));

    /// <summary>
    /// Porte de la face donnée : toutes les cases de l'arête qui regarde le voisin galactique de cette face, dans le
    /// sens horaire à l'écran, d'un coin à l'autre. La flotte qui émerge choisit sa case dans cette liste (n° 1382).
    /// </summary>
    public IReadOnlyList<Hex> Gate(int face) => gates[Hex.NormalizeFace(face)];

    /// <summary>Portes auxquelles appartient une case : aucune à l'intérieur, une sur une arête, deux sur un coin.</summary>
    public IReadOnlyList<int> GatesOf(Hex cell)
    {
        var faces = new List<int>(2);
        if (!Contains(cell)) return faces;
        for (int face = 0; face < Hex.Faces; face++)
            if (OnEdge(cell, face)) faces.Add(face);
        return faces;
    }

    /// <summary>Sur l'arête crénelée d'une face : le voisin par cette face sortirait du plateau par cette même arête.</summary>
    private bool OnEdge(Hex cell, int face) => Contains(cell) && Score(cell, face) >= Limit - 1;
}
