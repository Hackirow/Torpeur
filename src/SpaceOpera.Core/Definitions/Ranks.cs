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
/// Rangs de formation navals, du plus petit au plus grand (n° 699) : aile, escadrille, flottille, escadre, division,
/// flotte, armada. Aile et escadrille ne groupent que des parasites ; la flottille groupe des parasites ou des
/// vaisseaux. Ce sont des termes de rang : la formation elle-même est un groupe ou une force (n° 701, 703).
/// La patrouille est une mission, pas un échelon.
/// </summary>
public enum NavalEchelon { Aile, Escadrille, Flottille, Escadre, Division, Flotte, Armada }

/// <summary>Rangs de formation terrestres, du plus petit au plus grand (n° 700) : compagnie à armée.</summary>
public enum ArmyEchelon { Compagnie, Bataillon, Regiment, Brigade, Division, Corps, Armee }

/// <summary>
/// Nature d'une formation, la même pour les deux branches (n° 701, 703) : un groupe est fait d'unités (vaisseaux,
/// parasites, troupes), une force est faite de groupes.
/// </summary>
public enum FormationKind { Group, Force }

/// <summary>
/// Termes militaires affichés (branches Marine et Armée, n° 705). <see cref="Common"/> est le glossaire de la culture commune ; chaque empire ou nation
/// peut le personnaliser (JB, 8/12) en remplaçant une liste par <c>with</c>. Chaque liste suit l'ordre de son enum.
/// </summary>
public sealed record MilitaryTerms(
    IReadOnlyList<string> NavalRanks,
    IReadOnlyList<string> ArmyRanks,
    IReadOnlyList<string> NavalEchelons,
    IReadOnlyList<string> ArmyEchelons,
    IReadOnlyList<string> Branches,
    IReadOnlyList<string> Formations)
{
    public static readonly MilitaryTerms Common = new(
        NavalRanks:
        [
            "enseigne", "lieutenant", "capitaine de corvette", "capitaine de frégate", "capitaine de vaisseau",
            "commodore", "contre-amiral", "vice-amiral", "amiral",
        ],
        ArmyRanks: ["cadet", "lieutenant", "capitaine", "major", "colonel", "brigadier", "divisionnaire", "général", "maréchal"],
        NavalEchelons: ["aile", "escadrille", "flottille", "escadre", "division", "flotte", "armada"],
        ArmyEchelons: ["compagnie", "bataillon", "régiment", "brigade", "division", "corps", "armée"],
        Branches: ["Marine", "Armée"],
        Formations: ["groupe", "force"]);

    public string Branch(MilitaryBranch branch) => Branches[(int)branch];

    public string Formation(FormationKind kind) => Formations[(int)kind];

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
        if (Branches.Count != 2) yield return "2 branches attendues";
        if (Formations.Count != 2) yield return "groupe et force attendus";
    }
}

public static class Ranks
{
    public static string Name(MilitaryRank rank, MilitaryBranch branch) => MilitaryTerms.Common.Rank(rank, branch);

    /// <summary>
    /// Grade qui commande un rang de formation naval (n° 699) : capitaine de corvette l'aile, de frégate l'escadrille,
    /// de vaisseau la flottille, commodore l'escadre, contre-amiral la division, vice-amiral la flotte, amiral l'armada.
    /// </summary>
    public static MilitaryRank CommandOf(NavalEchelon echelon) => (MilitaryRank)((int)echelon + 3);

    /// <summary>
    /// Grade qui commande un rang de formation terrestre (n° 700) : capitaine la compagnie, major le bataillon,
    /// colonel le régiment, brigadier la brigade, divisionnaire la division, général le corps, maréchal l'armée.
    /// </summary>
    public static MilitaryRank CommandOf(ArmyEchelon echelon) => (MilitaryRank)((int)echelon + 3);

    /// <summary>Coefficient entre deux rangs successifs de la capacité de commandement (n° 714, Retenu CODE : 2).</summary>
    public const int CommandCapacityFactor = 2;

    /// <summary>
    /// Capacité de commandement d'un grade (n° 714) : chaque rang vaut <see cref="CommandCapacityFactor"/> fois le rang
    /// inférieur, à partir de 1 pour le lieutenant ; avec 2 : capitaine de corvette 2, de frégate 4, de vaisseau 8,
    /// commodore 16, contre-amiral 32, vice-amiral 64, amiral 128 points de commandement (n° 147) sans malus.
    /// </summary>
    public static int CommandCapacity(MilitaryRank rank, int factor = CommandCapacityFactor)
    {
        int capacity = 1;
        for (int r = (int)MilitaryRank.Rank2; r < (int)rank; r++) capacity *= factor;
        return capacity;
    }

    /// <summary>
    /// Coût de commandement d'une unité, en points (n° 147) : parasite 1, patrouilleur et escorteur 4, croiseur 8,
    /// batailleur et porteur 16. Stations au même barème que la coque du grade de leur commandant (Retenu CODE) :
    /// Bastion 4, Fort 8, Citadelle 16. Les coques civiles et le transporteur, hors ligne de bataille, coûtent 0.
    /// </summary>
    public static int CommandCost(ShipDesign design) => design.Station switch
    {
        StationClass.Bastion => 4,
        StationClass.Fort => 8,
        StationClass.Citadelle => 16,
        _ => design.Hull switch
        {
            HullCategory.Fighter or HullCategory.Bomber or HullCategory.Shuttle => 1,
            HullCategory.Patrol or HullCategory.Escort => 4,
            HullCategory.Cruiser => 8,
            HullCategory.Carrier or HullCategory.Battleship => 16,
            _ => 0,
        },
    };

    /// <summary>
    /// Commandant d'une unité (n° 715) : un capitaine commande un vaisseau ou une station ; la station prend le grade de
    /// sa taille (Retenu CODE) : capitaine de corvette au Bastion, de frégate au Fort, de vaisseau à la Citadelle.
    /// Commodore et au-dessus ne commandent que des formations, dont Fortifications et Grilles.
    /// </summary>
    public static MilitaryRank? CaptainOf(ShipDesign design) => design.Station switch
    {
        StationClass.Bastion => MilitaryRank.Rank3,
        StationClass.Fort => MilitaryRank.Rank4,
        StationClass.Citadelle => MilitaryRank.Rank5,
        _ => CaptainOf(design.Hull),
    };

    /// <summary>
    /// Grade du commandant d'un vaisseau (n° 699) : capitaine de corvette pour l'escorteur et le patrouilleur,
    /// de frégate pour le croiseur, de vaisseau pour le porteur et le cuirassé (batailleur) ; lieutenant pour un parasite
    /// (pilote, n° 704). Null pour les coques civiles, hors échelle militaire.
    /// </summary>
    public static MilitaryRank? CaptainOf(HullCategory hull) => hull switch
    {
        HullCategory.Patrol or HullCategory.Escort => MilitaryRank.Rank3,
        HullCategory.Cruiser => MilitaryRank.Rank4,
        HullCategory.Carrier or HullCategory.Battleship => MilitaryRank.Rank5,
        HullCategory.Fighter or HullCategory.Bomber or HullCategory.Shuttle => MilitaryRank.Rank2,
        _ => null,
    };
}

/// <summary>
/// Rang d'une sortie de parasites (n° 695, 699, 702, 709, 710) : aile, escadrille ou flottille, commandées par un capitaine
/// de corvette, de frégate ou de vaisseau. Le rang est fixé par l'effectif initial de la sortie et ne baisse pas avec les
/// pertes (JB, Q45) ; la capacité de chaque rang vient d'une technologie ou d'une doctrine. Valeurs par défaut
/// (Retenu CODE) : jusqu'à <see cref="AileMax"/> une aile, jusqu'à <see cref="EscadrilleMax"/> une escadrille, au-delà
/// une flottille.
/// </summary>
public sealed record ParasiteEchelons(int AileMax = 4, int EscadrilleMax = 12)
{
    public static readonly ParasiteEchelons Default = new();

    public NavalEchelon Of(int count) =>
        count <= AileMax ? NavalEchelon.Aile : count <= EscadrilleMax ? NavalEchelon.Escadrille : NavalEchelon.Flottille;
}

