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

    /// <summary>Ramène un angle en degrés dans ]-180, 180].</summary>
    public static double NormalizeDegrees(double degrees)
    {
        double r = degrees % 360.0;
        if (r <= -180.0) r += 360.0;
        else if (r > 180.0) r -= 360.0;
        return r;
    }
}
