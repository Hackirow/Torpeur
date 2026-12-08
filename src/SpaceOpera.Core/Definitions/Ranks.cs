namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Les neuf rangs militaires, communs à la marine et à l'armée (n° 680, 693). Le premier est celui des figurants
/// (n° 458). Le nom affiché dépend de la branche : <see cref="Ranks.NavalName"/> et <see cref="Ranks.ArmyName"/>.
/// </summary>
public enum MilitaryRank
{
    Rank1 = 1, Rank2, Rank3, Rank4, Rank5, Rank6, Rank7, Rank8, Rank9,
}

public enum MilitaryBranch { Navy, Army }

/// <summary>
/// Échelons navals, du plus petit au plus grand (n° 694, 695) : l'escadrille groupe des parasites, sous la flottille ;
/// le détachement est l'échelon pivot. La patrouille est une mission, pas un échelon.
/// </summary>
public enum NavalEchelon { Escadrille, Flottille, Escadre, Detachement, Flotte, Armada }

/// <summary>Échelons terrestres, du plus petit au plus grand (n° 679, 681) ; corps et brigade sont les pivots (n° 682).</summary>
public enum ArmyEchelon { Compagnie, Bataillon, Regiment, Brigade, Division, Corps, Armee }

public static class Ranks
{
    private static readonly string[] Naval =
    [
        "enseigne", "lieutenant", "capitaine de corvette", "capitaine de frégate", "capitaine de vaisseau",
        "commodore", "contre-amiral", "vice-amiral", "amiral",
    ];

    private static readonly string[] Army =
    [
        "cadet", "lieutenant", "capitaine", "major", "colonel",
        "brigadier", "divisionnaire", "général", "maréchal",
    ];

    public static string NavalName(MilitaryRank rank) => Naval[(int)rank - 1];

    public static string ArmyName(MilitaryRank rank) => Army[(int)rank - 1];

    public static string Name(MilitaryRank rank, MilitaryBranch branch) =>
        branch == MilitaryBranch.Navy ? NavalName(rank) : ArmyName(rank);

    /// <summary>
    /// Rang qui commande un échelon naval (n° 694) : flottille capitaine de vaisseau, escadre commodore, détachement
    /// contre-amiral, flotte vice-amiral, armada amiral. L'escadrille n'a pas de rang acté : null.
    /// </summary>
    public static MilitaryRank? CommandOf(NavalEchelon echelon) => echelon switch
    {
        NavalEchelon.Flottille => MilitaryRank.Rank5,
        NavalEchelon.Escadre => MilitaryRank.Rank6,
        NavalEchelon.Detachement => MilitaryRank.Rank7,
        NavalEchelon.Flotte => MilitaryRank.Rank8,
        NavalEchelon.Armada => MilitaryRank.Rank9,
        _ => null,
    };
}
