namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Les neuf rangs militaires, communs à la marine et à l'armée (n° 680, 693). Le premier est celui des figurants
/// (n° 458). Le nom affiché dépend de la branche et des termes de l'empire (<see cref="MilitaryTerms"/>).
/// </summary>
public enum MilitaryRank
{
    Rank1 = 1, Rank2, Rank3, Rank4, Rank5, Rank6, Rank7, Rank8, Rank9,
}

public enum MilitaryBranch { Navy, Army }

/// <summary>
/// Échelons navals, du plus petit au plus grand (n° 694, 695) : l'escadrille groupe des parasites, sous la flottille ;
/// la division est l'échelon pivot. La patrouille est une mission, pas un échelon.
/// </summary>
public enum NavalEchelon { Escadrille, Flottille, Escadre, Division, Flotte, Armada }

/// <summary>Échelons terrestres, du plus petit au plus grand (n° 679, 681) ; corps et brigade sont les pivots (n° 682).</summary>
public enum ArmyEchelon { Compagnie, Bataillon, Regiment, Brigade, Division, Corps, Armee }

/// <summary>
/// Termes militaires affichés. <see cref="Common"/> est le glossaire de la culture commune ; chaque empire ou nation
/// peut le personnaliser (JB, 8/12) en remplaçant une liste par <c>with</c>. Chaque liste suit l'ordre de son enum.
/// </summary>
public sealed record MilitaryTerms(
    IReadOnlyList<string> NavalRanks,
    IReadOnlyList<string> ArmyRanks,
    IReadOnlyList<string> NavalEchelons,
    IReadOnlyList<string> ArmyEchelons)
{
    public static readonly MilitaryTerms Common = new(
        NavalRanks:
        [
            "enseigne", "lieutenant", "capitaine de corvette", "capitaine de frégate", "capitaine de vaisseau",
            "commodore", "contre-amiral", "vice-amiral", "amiral",
        ],
        ArmyRanks: ["cadet", "lieutenant", "capitaine", "major", "colonel", "brigadier", "divisionnaire", "général", "maréchal"],
        NavalEchelons: ["escadrille", "flottille", "escadre", "division", "flotte", "armada"],
        ArmyEchelons: ["compagnie", "bataillon", "régiment", "brigade", "division", "corps", "armée"]);

    public string Rank(MilitaryRank rank, MilitaryBranch branch) =>
        (branch == MilitaryBranch.Navy ? NavalRanks : ArmyRanks)[(int)rank - 1];

    public string Echelon(NavalEchelon echelon) => NavalEchelons[(int)echelon];

    public string Echelon(ArmyEchelon echelon) => ArmyEchelons[(int)echelon];

    /// <summary>Termes incomplets d'un empire : une liste qui n'a pas le nombre attendu de noms.</summary>
    public IEnumerable<string> Validate()
    {
        if (NavalRanks.Count != 9) yield return "9 grades de marine attendus";
        if (ArmyRanks.Count != 9) yield return "9 grades d'armée attendus";
        if (NavalEchelons.Count != Enum.GetValues<NavalEchelon>().Length) yield return "échelons navals incomplets";
        if (ArmyEchelons.Count != Enum.GetValues<ArmyEchelon>().Length) yield return "échelons terrestres incomplets";
    }
}

public static class Ranks
{
    public static string Name(MilitaryRank rank, MilitaryBranch branch) => MilitaryTerms.Common.Rank(rank, branch);

    /// <summary>
    /// Rang qui commande un échelon naval (n° 694) : flottille capitaine de vaisseau, escadre commodore, division
    /// contre-amiral, flotte vice-amiral, armada amiral. L'escadrille n'a pas de rang acté : null.
    /// </summary>
    public static MilitaryRank? CommandOf(NavalEchelon echelon) => echelon switch
    {
        NavalEchelon.Flottille => MilitaryRank.Rank5,
        NavalEchelon.Escadre => MilitaryRank.Rank6,
        NavalEchelon.Division => MilitaryRank.Rank7,
        NavalEchelon.Flotte => MilitaryRank.Rank8,
        NavalEchelon.Armada => MilitaryRank.Rank9,
        _ => null,
    };
}
