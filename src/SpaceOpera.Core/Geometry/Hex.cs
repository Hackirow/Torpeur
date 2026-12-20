namespace SpaceOpera.Core.Geometry;

/// <summary>
/// Hexagone en coordonnées axiales entières (n° 1356, 1363), position ou vecteur (vitesse en hexagones par impulse,
/// n° 1361). Maille à sommet en haut, lignes impaires décalées d'un demi-pas vers la droite, r croissant vers le bas
/// de la carte : c'est la maille de la planche ART, la même au sol, dans le système et dans la galaxie.
/// </summary>
public readonly record struct Hex(int Q, int R)
{
    public static readonly Hex Zero = new(0, 0);

    /// <summary>Nombre de faces, et donc de caps possibles.</summary>
    public const int Faces = 6;

    /// <summary>
    /// Voisin de chaque face, dans l'ordre de la planche ART, sens horaire à l'écran : 0 nord-est, 1 est, 2 sud-est,
    /// 3 sud-ouest, 4 ouest, 5 nord-ouest. Cet ordre est fixe : tout parcours de voisins le suit (déterminisme).
    /// </summary>
    public static readonly IReadOnlyList<Hex> Directions =
        [new(1, -1), new(1, 0), new(0, 1), new(-1, 1), new(-1, 0), new(0, -1)];

    public static Hex operator +(Hex a, Hex b) => new(a.Q + b.Q, a.R + b.R);
    public static Hex operator -(Hex a, Hex b) => new(a.Q - b.Q, a.R - b.R);
    public static Hex operator *(Hex a, int k) => new(a.Q * k, a.R * k);

    /// <summary>Longueur du vecteur en hexagones : distance à l'origine.</summary>
    public int Length => (Math.Abs(Q) + Math.Abs(R) + Math.Abs(Q + R)) / 2;

    /// <summary>Distance en hexagones, sans diagonale : les portées sont des anneaux exacts.</summary>
    public int DistanceTo(Hex other) => (other - this).Length;

    /// <summary>Ramène un numéro de face dans 0..5.</summary>
    public static int NormalizeFace(int face) => ((face % Faces) + Faces) % Faces;

    /// <summary>Voisin par la face donnée.</summary>
    public Hex Neighbor(int face) => this + Directions[NormalizeFace(face)];

    /// <summary>Les six voisins, dans l'ordre des faces.</summary>
    public IEnumerable<Hex> Neighbors()
    {
        for (int face = 0; face < Faces; face++) yield return this + Directions[face];
    }

    /// <summary>Tourne le vecteur de <paramref name="sixths"/> sixièmes de tour, sens horaire à l'écran.</summary>
    public Hex Rotate(int sixths)
    {
        var h = this;
        for (int i = NormalizeFace(sixths); i > 0; i--) h = new Hex(-h.R, h.Q + h.R);
        return h;
    }

    /// <summary>Anneau des hexagones à la distance exacte <paramref name="radius"/>, à partir de la face 4, sens horaire.</summary>
    public IEnumerable<Hex> Ring(int radius)
    {
        if (radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        if (radius == 0)
        {
            yield return this;
            yield break;
        }
        var h = this + Directions[4] * radius;
        for (int side = 0; side < Faces; side++)
            for (int step = 0; step < radius; step++)
            {
                yield return h;
                h = h.Neighbor(side);
            }
    }

    /// <summary>Coordonnées décalées « odd-r » des fichiers et de l'affichage : colonne et ligne.</summary>
    public (int Column, int Row) ToOffset() => (Q + (R - (R & 1)) / 2, R);

    public static Hex FromOffset(int column, int row) => new(column - (row - (row & 1)) / 2, row);

    /// <summary>Centre de l'hexagone dans le plan, pour un hexagone de largeur 1 (y vers le bas de la carte).</summary>
    public Vec2 ToPlane() => new(Q + R / 2.0, R * Math.Sqrt(3) / 2);

    /// <summary>Hexagone qui contient un point du plan (arrondi cubique) ; inverse de <see cref="ToPlane"/>.</summary>
    public static Hex FromPlane(Vec2 point)
    {
        double r = point.Y / (Math.Sqrt(3) / 2), q = point.X - r / 2;
        return Round(q, r);
    }

    /// <summary>Hexagone le plus proche de coordonnées axiales fractionnaires (arrondi cubique).</summary>
    private static Hex Round(double q, double r)
    {
        double s = -q - r;
        double rq = Math.Round(q), rr = Math.Round(r), rs = Math.Round(s);
        double dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);
        if (dq > dr && dq > ds) rq = -rr - rs;
        else if (dr > ds) rr = -rq - rs;
        return new Hex((int)rq, (int)rr);
    }

    /// <summary>
    /// Hexagone atteint en avançant de <paramref name="steps"/> hexagones sur la droite qui mène à
    /// <paramref name="target"/> ; la cible elle-même si elle est à cette distance ou plus près. Le point rendu est
    /// exactement à <paramref name="steps"/> hexagones du départ. Un léger décalage fixe départage les demi-pas.
    /// </summary>
    public Hex StepToward(Hex target, int steps)
    {
        int distance = DistanceTo(target);
        if (steps >= distance) return target;
        if (steps <= 0) return this;
        double t = (double)steps / distance;
        return Round(Q + (target.Q - Q) * t + 1e-6, R + (target.R - R) * t + 1e-6);
    }

    /// <summary>Angle d'une face dans le plan, en radians : 0 pour l'est (face 1), sens horaire à l'écran.</summary>
    public static double FaceAngle(int face) => (NormalizeFace(face) - 1) * Math.PI / 3;

    /// <summary>Face la plus proche d'un angle du plan (radians, 0 = est).</summary>
    public static int FaceOfAngle(double radians) => NormalizeFace((int)Math.Round(radians / (Math.PI / 3), MidpointRounding.AwayFromZero) + 1);

    /// <summary>
    /// Faces de cet hexagone tournées vers <paramref name="target"/> : une seule, ou les deux faces voisines quand la
    /// cible est exactement sur la limite entre elles. Vide si la cible est dans le même hexagone. Calcul entier.
    /// </summary>
    public IReadOnlyList<int> FacesToward(Hex target)
    {
        var d = target - this;
        if (d == Zero) return [];
        // Coordonnées cubiques (x, y, z) = (q, −q − r, r) ; a = x − y, b = y − z, c = z − x.
        int a = 2 * d.Q + d.R, b = -d.Q - 2 * d.R, c = d.R - d.Q;
        ReadOnlySpan<int> scores = [-c, a, -b, c, -a, b];
        int best = int.MinValue;
        foreach (int s in scores) best = Math.Max(best, s);
        var faces = new List<int>(2);
        for (int face = 0; face < Faces; face++)
            if (scores[face] == best) faces.Add(face);
        return faces;
    }
}
