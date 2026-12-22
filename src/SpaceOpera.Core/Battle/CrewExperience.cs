namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;

/// <summary>
/// Rangs d'expérience (n° 1621, libellés du n° 1728) : Novice, Rodée, Éprouvée, Chevronnée, Illustre.
/// Clés du glossaire : rank.novice, rank.seasoned, rank.proven, rank.veteran, rank.illustrious.
/// </summary>
public enum ExperienceRank { Novice, Seasoned, Proven, Veteran, Illustrious }

/// <summary>
/// Expérience d'un équipage en bataille (n° 1620, 1621, 1631, 1702). Jauge de 0 à 100, cinq rangs de 20 points ;
/// les effets s'appliquent par rang. Le rang Rodée (régulière) est neutre : c'est l'équipage par défaut.
/// L'expérience agit sur les procédures et les choix humains, jamais sur une portée, une puissance ou un
/// pourcentage affiché (n° 1620).
/// </summary>
public static class CrewExperience
{
    public const int Max = 100, PointsPerRank = 20;
    /// <summary>Équipage par défaut : début du rang Rodée, le plus haut que donne l'entraînement (n° 1622).</summary>
    public const int Default = 20;
    public const string ModifierSource = "crew";

    /// <summary>Contexte des moves de bord (n° 1631) : −10, 0, +5, +10, +15.</summary>
    private static readonly int[] Context = [-10, 0, 5, 10, 15];

    /// <summary>
    /// Vitesse de réparation et de réarmement en % (n° 1702 : ×0,75 à ×1,25). Retenu (CODE) : Rodée reste neutre
    /// et les rangs suivants montent au prorata du contexte des moves (n° 1631), soit 75, 100, 108, 117, 125.
    /// </summary>
    private static readonly int[] Speed = [75, 100, 108, 117, 125];

    /// <summary>Chute de cohésion en % (n° 1702 : ×1,25 à ×0,75), même découpage : 125, 100, 92, 83, 75.</summary>
    private static readonly int[] Drop = [125, 100, 92, 83, 75];

    public static ExperienceRank RankOf(int experience) =>
        (ExperienceRank)Math.Min((int)ExperienceRank.Illustrious, Math.Clamp(experience, 0, Max) / PointsPerRank);

    public static string GlossaryKey(ExperienceRank rank) => "rank." + rank.ToString().ToLowerInvariant();

    public static int MoveContext(int experience) => Context[(int)RankOf(experience)];
    public static int SpeedPercent(int experience) => Speed[(int)RankOf(experience)];
    public static int CohesionDropPercent(int experience) => Drop[(int)RankOf(experience)];

    /// <summary>Modificateur de contexte d'un move de bord, absent pour un équipage Rodée.</summary>
    public static IEnumerable<MoveModifier> Modifiers(int experience)
    {
        int context = MoveContext(experience);
        if (context != 0) yield return new MoveModifier(ModifierSource, context);
    }

    /// <summary>Délai de réarmement d'un parasite à l'appontage, arrondi au-dessus, au moins 1 impulse.</summary>
    public static int RearmImpulses(int baseImpulses, int experience)
    {
        int speed = SpeedPercent(experience);
        return Math.Max(1, (baseImpulses * 100 + speed - 1) / speed);
    }

    /// <summary>Intervalle du PC avaries : une case tous les N impulses, N divisé par la vitesse, au moins 1.</summary>
    public static int RepairInterval(int baseImpulses, int experience) =>
        Math.Max(1, baseImpulses * 100 / SpeedPercent(experience));

    /// <summary>
    /// Avant le premier impulse : chaque escadre dont l'équipage n'est pas Rodée inscrit son rang au journal,
    /// cause des effets qui suivent. Valeurs : expérience, rang, contexte des moves, vitesse %, chute de cohésion %.
    /// </summary>
    public static void Announce(BattleState state, BattleJournal journal)
    {
        foreach (var sq in state.Squadrons.OrderBy(q => q.Id.Value))
        {
            var rank = RankOf(sq.CrewExperience);
            if (rank == ExperienceRank.Seasoned) continue;
            journal.Add(0, "Commands", "CrewExperience", sq.Id.Value, sq.Side.Value, null,
                sq.CrewExperience, (int)rank, MoveContext(sq.CrewExperience), SpeedPercent(sq.CrewExperience),
                CohesionDropPercent(sq.CrewExperience));
        }
    }
}
