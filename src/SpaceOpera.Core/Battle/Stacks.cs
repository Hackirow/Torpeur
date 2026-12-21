namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;

/// <summary>
/// Stacks (n° 1362) : un pion par hexagone ; plusieurs pions d'un même camp dans un même hexagone forment un stack,
/// dont toutes les unités ont la même orientation. Les salves et les escadrilles restent des pions à part (n° 1368).
/// Retenu (CODE) : un pion qui entre dans l'hexagone d'un stack prend la face des pions déjà présents ; si aucun ne
/// l'était, la face du plus petit identifiant. Le vecteur reste propre à chaque pion : deux pions aux vecteurs
/// différents se séparent à l'impulse suivant. Les stations, qui tournent par sixièmes de tour (n° 758), n'entrent
/// pas dans un stack. Viser un stack tire la cible de chaque coup (n° 1412, <see cref="DrawTarget"/>).
/// </summary>
public static class Stacks
{
    /// <summary>Stacks en ligne : pions actifs d'un même camp partageant un hexagone, par ordre d'identifiant.</summary>
    public static IReadOnlyList<IReadOnlyList<ShipState>> Of(IEnumerable<ShipState> ships) =>
        [.. ships.Where(InStack)
            .GroupBy(s => (s.Side.Value, s.Hex.Q, s.Hex.R))
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<ShipState>)[.. g.OrderBy(s => s.Id.Value)])];

    /// <summary>
    /// Fin du mouvement : aligne chaque stack sur la face de référence et journalise chaque pion réaligné
    /// (<c>StackAligned</c> : source le pion, cible le pion de référence, valeurs ancienne et nouvelle face).
    /// </summary>
    public static void Align(BattleState state, IReadOnlyList<ShipState> ships, IReadOnlyDictionary<int, Hex> before, BattleJournal journal)
    {
        foreach (var stack in Of(ships))
        {
            var reference = stack.FirstOrDefault(s => before.TryGetValue(s.Id.Value, out var h) && h == s.Hex) ?? stack[0];
            foreach (var ship in stack)
            {
                if (ship.Facing == reference.Facing) continue;
                journal.Add(state.Impulse, "Movement", "StackAligned", ship.Id.Value, reference.Id.Value, null, ship.Facing, reference.Facing);
                ship.Facing = reference.Facing;
            }
        }
    }

    /// <summary>
    /// Ordre de remplissage de la mini-carte (n° 1385), en faces relatives au cap ; null = case centrale. Retenu (CODE),
    /// d'après la planche 26 d'ART : le pavillon au centre, puis le front, les flancs (bâbord, tribord), les avants
    /// (bâbord, tribord) et le dos ; au-delà de sept vaisseaux, on repart du centre.
    /// </summary>
    private static readonly int?[] FillOrder = [null, 0, 4, 2, 5, 1, 3];

    /// <summary>
    /// Mini-carte d'un stack (n° 1385) : la place de chaque vaisseau sur la rosette de 7 cases (3 hexagones de diamètre),
    /// en face relative au cap commun (null = centre). Les vaisseaux sont rangés par escadre puis par identifiant, si bien
    /// que le pavillon de la première escadre (n° 556, premier en ligne) tient le centre. La mini-carte ne compte que pour
    /// les positions : elle ne change aucune portée.
    /// </summary>
    public static IReadOnlyList<(ShipState Ship, int? Cell)> MiniMap(IEnumerable<ShipState> stack) =>
        [.. stack.OrderBy(s => s.Squadron.Value).ThenBy(s => s.Id.Value).Select((s, i) => (s, CellOf(i)))];

    /// <summary>Case de la mini-carte du rang-ième vaisseau dans l'ordre de remplissage (null = centre).</summary>
    public static int? CellOf(int rank) => FillOrder[rank % FillOrder.Length];

    /// <summary>
    /// Vaisseau placé du côté du tireur sur la mini-carte (n° 1412) : sa case de bord regarde une des faces tournées vers
    /// le tireur (deux sur une limite). Le centre n'est d'aucun côté, ni un tireur dans le même hexagone.
    /// </summary>
    public static bool FacesShooter(int? cell, int facing, IReadOnlyList<int> shooterFaces) =>
        cell is { } c && shooterFaces.Contains(Hex.NormalizeFace(facing + c));

    /// <summary>Poids d'un vaisseau du côté du tireur dans le tirage (n° 1412, 1619, valeur de départ).</summary>
    public const int ShooterSideWeight = 2;

    /// <summary>Poids du vaisseau au centre de la mini-carte dans le tirage (n° 1619, valeur de départ).</summary>
    public const double CentreWeight = 0.5;

    /// <summary>Poids de rosace d'une case pour un tireur : face au tireur ×2, centre ×½, autre case ×1 (n° 1619).</summary>
    public static double RosaceWeight(int? cell, int facing, IReadOnlyList<int> shooterFaces) =>
        cell is null ? CentreWeight : FacesShooter(cell, facing, shooterFaces) ? ShooterSideWeight : 1;

    /// <summary>Chances sur 3 que le coup reste sur la cible désignée (n° 1412, valeur de départ).</summary>
    public const int KeepThirds = 2;

    /// <summary>
    /// Cible d'un coup tiré sur un stack (n° 1412) : la cible désignée avec 2 chances sur 3 ; sinon un autre vaisseau du
    /// stack, détecté par le camp du tireur, tiré au prorata de la masse ; un vaisseau placé du côté du tireur sur la
    /// mini-carte pèse double, celui du centre pèse moitié (n° 1619). Un pion seul n'est jamais dévié, et une cible non détectée n'entre pas au tirage. Chaque
    /// déviation est journalisée (<c>StackDiverted</c>, valeur : cible désignée). Les leurres (n° 856) entreront au tirage
    /// quand ils seront codés.
    /// </summary>
    public static (ShipState Ship, Contact Contact) DrawTarget(BattleState state, ShipState shooter, ShipState target, Contact contact,
        ContactTable table, int shot, BattleJournal journal)
    {
        if (!InStack(target)) return (target, contact);
        var stack = state.Ships.Where(s => s.Side == target.Side && s.Hex == target.Hex && InStack(s)).ToList();
        var shooterFaces = target.Hex.FacesToward(shooter.Hex);
        var others = MiniMap(stack)
            .Where(x => x.Ship.Id != target.Id)
            .Select(x => (x.Ship, Contact: table.Find(x.Ship.Id.Value),
                Weight: x.Ship.Mass * RosaceWeight(x.Cell, target.Facing, shooterFaces)))
            .Where(x => x.Contact is { Level: > ContactLevel.None } c && !c.IsGhost(state.Impulse))
            .OrderBy(x => x.Ship.Id.Value)
            .ToList();
        if (others.Count == 0) return (target, contact);
        if (Rng.Below(state.Seed, DrawPurpose.StackTarget, state.Impulse, shooter.Id.Value, 2 * shot, 3) < KeepThirds) return (target, contact);
        double total = others.Sum(x => x.Weight);
        double pick = Rng.Uniform(state.Seed, DrawPurpose.StackTarget, state.Impulse, shooter.Id.Value, 2 * shot + 1) * total;
        var chosen = others[^1];
        foreach (var x in others)
        {
            if (pick < x.Weight) { chosen = x; break; }
            pick -= x.Weight;
        }
        journal.Add(state.Impulse, "Fire", "StackDiverted", shooter.Id.Value, chosen.Ship.Id.Value, null, target.Id.Value);
        return (chosen.Ship, chosen.Contact!);
    }

    private static bool InStack(ShipState ship) => ship.Status == ShipStatus.Active && !ship.Design.IsStation;
}
