namespace SpaceOpera.Core.Diplomacy;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;

/// <summary>
/// Règles de la relation entre deux nations (n° 1744) et des traités (n° 619, 1642, 1747). Tout est en entiers.
/// La négociation elle-même (jet ou horloge de l'ambassadrice, vote, n° 1746) n'est pas ici : ces règles disent
/// seulement si un traité est ouvert, puis l'inscrivent.
/// </summary>
public static class DiplomacyRules
{
    public const string Phase = "Diplomacy";
    public const int StartScore = 50;
    /// <summary>Points perdus par cran d'écart moyen sur les six axes (n° 1744).</summary>
    public const int PointsPerStep = 10;
    public const int MinAct = 5;
    public const int MaxAct = 20;

    /// <summary>
    /// Score de départ : 50, moins 10 points par cran d'écart moyen entre les deux positions. L'écart moyen est la
    /// somme des écarts divisée par six ; un seul arrondi, vers le bas. Une nation sans position est au centre.
    /// </summary>
    public static int BaseScore(Nation a, Nation b)
    {
        int gap = 0;
        for (int axis = 0; axis < Nation.Axes; axis++)
            gap += Math.Abs(At(a, axis) - At(b, axis));
        return StartScore - PointsPerStep * gap / Nation.Axes;
    }

    /// <summary>Score de la relation, de 0 à 100 : score de départ plus la mémoire des actes.</summary>
    public static int Score(World world, string a, string b)
    {
        int memory = world.RelationOf(a, b)?.Memory.Sum(act => act.Value) ?? 0;
        return Math.Clamp(BaseScore(world.Nation(a), world.Nation(b)) + memory, 0, 100);
    }

    /// <summary>
    /// Score qu'un traité demande : non-agression 25, commerce et passage 50, alliances 75 (n° 619) ; paix et trêve se
    /// négocient quel que soit le score (n° 1642). Le prêt-bail n'a pas de seuil acté : null, il ne s'ouvre pas.
    /// </summary>
    public static int? Threshold(TreatyKind kind) => kind switch
    {
        TreatyKind.NonAggression => 25,
        TreatyKind.Passage or TreatyKind.Trade => 50,
        TreatyKind.DefensiveAlliance or TreatyKind.Alliance => 75,
        TreatyKind.Truce or TreatyKind.Peace => 0,
        _ => null,
    };

    /// <summary>Vrai si le score des deux nations ouvre ce traité et qu'il n'est pas déjà en vigueur.</summary>
    public static bool IsOpen(World world, string a, string b, TreatyKind kind) =>
        Threshold(kind) is int threshold
        && Score(world, a, b) >= threshold
        && world.RelationOf(a, b)?.Treaties.Contains(kind) != true;

    /// <summary>Inscrit un traité s'il est ouvert. Le journal garde le score et le seuil.</summary>
    public static bool Sign(World world, string a, string b, TreatyKind kind, BattleJournal journal)
    {
        int score = Score(world, a, b);
        if (!IsOpen(world, a, b, kind))
        {
            journal.Add(Cycle(world), Phase, "TreatyRefused:" + kind, Index(world, a), Index(world, b), null, score, Threshold(kind) ?? -1);
            return false;
        }
        Ensure(world, a, b).Treaties.Add(kind);
        journal.Add(Cycle(world), Phase, "TreatySigned:" + kind, Index(world, a), Index(world, b), null, score, Threshold(kind)!.Value);
        return true;
    }

    /// <summary>
    /// Rompt un traité : il sort de la relation et la rupture entre en mémoire avec son coût, de 5 à 20 points
    /// (n° 1744). Le coût en capital politique (n° 619) viendra avec le capital.
    /// </summary>
    public static bool Break(World world, string a, string b, TreatyKind kind, int cost, BattleJournal journal)
    {
        var relation = world.RelationOf(a, b);
        if (relation is null || !relation.Treaties.Remove(kind)) return false;
        var broken = journal.Add(Cycle(world), Phase, "TreatyBroken:" + kind, Index(world, a), Index(world, b), null);
        Remember(world, a, b, "treaty-broken", -Math.Abs(cost), journal, broken);
        return true;
    }

    /// <summary>Ajoute un acte à la mémoire de deux nations. Sa valeur va de ±5 à ±20 (n° 1744).</summary>
    public static void Remember(World world, string a, string b, string kind, int value, BattleJournal journal, EventId? cause = null)
    {
        if (Math.Abs(value) is < MinAct or > MaxAct)
            throw new ArgumentOutOfRangeException(nameof(value), value, "un acte pèse de ±5 à ±20 points (n° 1744)");
        Ensure(world, a, b).Memory.Add(new MemoryAct { Kind = kind, Cycle = world.Cycle, Value = value });
        journal.Add(Cycle(world), Phase, "ActRemembered:" + kind, Index(world, a), Index(world, b), cause, value, Score(world, a, b));
    }

    private static Relation Ensure(World world, string a, string b)
    {
        var relation = world.RelationOf(a, b);
        if (relation is not null) return relation;
        if (a == b) throw new ArgumentException("une relation lie deux nations différentes", nameof(b));
        _ = world.Nation(a);
        _ = world.Nation(b);
        relation = new Relation { A = a, B = b };
        world.Relations.Add(relation);
        return relation;
    }

    private static int At(Nation nation, int axis) => nation.Position is { } position ? position[axis] : 0;

    internal static int Index(World world, string nation)
    {
        for (int i = 0; i < world.Nations.Count; i++)
            if (world.Nations[i].Id == nation) return i;
        return -1;
    }

    private static int Cycle(World world) => (int)Math.Min(int.MaxValue, world.Cycle);
}
