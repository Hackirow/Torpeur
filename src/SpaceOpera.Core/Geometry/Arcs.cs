namespace SpaceOpera.Core.Geometry;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Quatre secteurs de 90° bornés par les diagonales de la proue (décision n° 291).
/// Convention : un angle exactement sur une diagonale appartient au flanc.
/// </summary>
public static class Arcs
{
    /// <summary>
    /// Secteur d'un vaisseau exposé à une menace venant de <paramref name="threatPosition"/>.
    /// <paramref name="rolled"/> traduit l'inversion bâbord et tribord (n° 81).
    /// </summary>
    public static Sector ExposedSector(Vec2 shipPosition, double heading, bool rolled, Vec2 threatPosition)
    {
        // Repère du vaisseau : x vers la proue, y vers bâbord (repère direct).
        var d = threatPosition - shipPosition;
        double cos = Math.Cos(heading), sin = Math.Sin(heading);
        double forward = d.X * cos + d.Y * sin;
        double left = -d.X * sin + d.Y * cos;
        // Comparaison directe des composantes : une diagonale exacte tombe sur le flanc.
        if (Math.Abs(left) < forward) return Sector.Bow;
        if (Math.Abs(left) < -forward) return Sector.Stern;
        bool portSide = left > 0;
        if (rolled) portSide = !portSide;
        return portSide ? Sector.Port : Sector.Starboard;
    }

    /// <summary>Demi-angle du cône nu, droit devant et droit derrière (n° 1052 : arc de 135° par flanc, 45° nus).</summary>
    public const double BareConeHalfDegrees = 22.5;

    /// <summary>
    /// Flanc dont le déflecteur reçoit un tir venant de <paramref name="threatPosition"/> (n° 1052) : chaque déflecteur de
    /// flanc couvre 135°, selon l'angle d'arrivée et non le secteur touché ; null dans le cône nu de 45° devant ou derrière.
    /// Un angle exactement sur la limite est couvert (Retenu CODE). Ne vaut que pour un vaisseau : une station garde un
    /// déflecteur par côté (n° 687).
    /// </summary>
    public static Sector? ShieldSide(Vec2 shipPosition, double heading, bool rolled, Vec2 threatPosition)
    {
        var d = threatPosition - shipPosition;
        double cos = Math.Cos(heading), sin = Math.Sin(heading);
        double forward = d.X * cos + d.Y * sin;
        double left = -d.X * sin + d.Y * cos;
        if (Math.Abs(left) < Math.Abs(forward) * Math.Tan(BareConeHalfDegrees * Math.PI / 180.0)) return null;
        bool portSide = left > 0;
        if (rolled) portSide = !portSide;
        return portSide ? Sector.Port : Sector.Starboard;
    }

    /// <summary>Ramène un angle en degrés dans ]-180, 180].</summary>
    public static double NormalizeDegrees(double degrees)
    {
        double r = degrees % 360.0;
        if (r <= -180.0) r += 360.0;
        else if (r > 180.0) r -= 360.0;
        return r;
    }
}
