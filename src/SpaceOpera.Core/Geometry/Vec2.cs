namespace SpaceOpera.Core.Geometry;

/// <summary>Vecteur 2D en UDT (distance) ou UDT par impulse (vitesse).</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static readonly Vec2 Zero = new(0, 0);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);

    public double Length => Math.Sqrt(X * X + Y * Y);

    /// <summary>Vecteur unitaire de cap (radians, 0 = +X).</summary>
    public static Vec2 FromHeading(double heading) => new(Math.Cos(heading), Math.Sin(heading));
}
