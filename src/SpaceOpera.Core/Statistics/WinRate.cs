namespace SpaceOpera.Core.Statistics;

public readonly record struct Interval(double Low, double High)
{
    public bool Contains(double p) => p >= Low && p <= High;
    public double HalfWidth => (High - Low) / 2;
}

/// <summary>Outils statistiques des duels d'équilibrage (onglet Spécification, « Tests et outils statistiques »).</summary>
public static class WinRate
{
    public const double Z95 = 1.959963984540054;

    /// <summary>Intervalle de Wilson pour k victoires sur n duels.</summary>
    public static Interval Wilson(int wins, int n, double z = Z95)
    {
        if (n <= 0) throw new ArgumentOutOfRangeException(nameof(n));
        double p = (double)wins / n;
        double z2 = z * z;
        double denominator = 1 + z2 / n;
        double center = (p + z2 / (2 * n)) / denominator;
        double half = z * Math.Sqrt(p * (1 - p) / n + z2 / (4.0 * n * n)) / denominator;
        return new Interval(center - half, center + half);
    }

    /// <summary>Nombre de duels pour une marge e autour de p : n = z² p (1 − p) ÷ e².</summary>
    public static int SampleSize(double p, double margin, double z = Z95)
        => (int)Math.Ceiling(z * z * p * (1 - p) / (margin * margin));

    /// <summary>
    /// Statistique de McNemar à graines communes : b = duels gagnés par la seule variante A,
    /// c = par la seule variante B. À comparer à 3,84 (95 %).
    /// </summary>
    public static double McNemar(int onlyA, int onlyB)
        => onlyA + onlyB == 0 ? 0 : Math.Pow(onlyA - onlyB, 2) / (onlyA + onlyB);
}
