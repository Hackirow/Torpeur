namespace SpaceOpera.Core.Random;

/// <summary>Usage d'un tirage : chaque usage a son propre flux (décision n° 297, P12).</summary>
public enum DrawPurpose : ushort
{
    Hit = 1,
    Damage = 2,
    Cell = 3,
    CorePenetration = 4,
    Explosion = 5,
    Detection = 6,
    Interception = 7,
    Move = 8,
    Scenario = 9,
    StackTarget = 10,
    /// <summary>Ordre d'application des scènes qui touchent un même objet (n° 1807).</summary>
    SceneOrder = 11,
    /// <summary>Tirage de l'étoile et des éléments d'un système (n° 1844 à 1847).</summary>
    Generation = 12,
    /// <summary>Graine d'une bataille jouée par la scène navale : (cycle, rang du système).</summary>
    BattleSeed = 13,
    /// <summary>Force qui fonde la première quand plusieurs le peuvent au même cycle : (cycle, rang du système).</summary>
    FoundingOrder = 14,
    /// <summary>Humeur d'une nation chaotique pour une phase : (phase, rang de la nation) (n° 2046).</summary>
    Mood = 15,
}

/// <summary>
/// Aléa compté : chaque tirage est dérivé de (graine, usage, impulse, acteur, index) par mélange SplitMix64.
/// Aucun état global. Deux variantes d'un scénario reçoivent donc les mêmes tirages pour les mêmes acteurs,
/// ce qui permet les comparaisons à graines communes.
/// </summary>
public static class Rng
{
    public static ulong Draw(ulong seed, DrawPurpose purpose, int impulse, int actor, int index)
    {
        ulong h = Mix(seed ^ 0x9E3779B97F4A7C15UL);
        h = Mix(h ^ (ulong)purpose);
        h = Mix(h ^ (uint)impulse);
        h = Mix(h ^ (uint)actor);
        return Mix(h ^ (uint)index);
    }

    /// <summary>Réel uniforme dans [0, 1[ sur 53 bits.</summary>
    public static double Uniform(ulong seed, DrawPurpose purpose, int impulse, int actor, int index)
        => (Draw(seed, purpose, impulse, actor, index) >> 11) * (1.0 / (1UL << 53));

    /// <summary>Entier uniforme dans [0, n[, sans biais de modulo (méthode de Lemire).</summary>
    public static int Below(ulong seed, DrawPurpose purpose, int impulse, int actor, int index, int n)
    {
        if (n <= 0) throw new ArgumentOutOfRangeException(nameof(n));
        ulong x = Draw(seed, purpose, impulse, actor, index);
        return (int)((UInt128)x * (uint)n >> 64);
    }

    private static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}

/// <summary>Suite de tirages pour un même contexte (usage, impulse, acteur) : l'index avance à chaque tirage.</summary>
public struct RngStream(ulong seed, DrawPurpose purpose, int impulse, int actor)
{
    private int _index;

    public double NextUniform() => Rng.Uniform(seed, purpose, impulse, actor, _index++);
    public int NextBelow(int n) => Rng.Below(seed, purpose, impulse, actor, _index++, n);
    public bool Chance(double p) => NextUniform() < p;
}
