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

    /// <summary>Chances sur 3 que le coup reste sur la cible désignée (n° 1412, valeur de départ).</summary>
    public const int KeepThirds = 2;

    /// <summary>
    /// Cible d'un coup tiré sur un stack (n° 1412) : la cible désignée avec 2 chances sur 3 ; sinon un autre vaisseau du
    /// stack, détecté par le camp du tireur, tiré au prorata de la masse. Un pion seul n'est jamais dévié, et une cible
    /// non détectée n'entre pas au tirage. Chaque déviation est journalisée (<c>StackDiverted</c>, valeur : cible désignée).
    /// À venir avec la mini-carte (n° 1385) et les leurres (n° 856) : poids double du côté du tireur, leurres au tirage.
    /// </summary>
    public static (ShipState Ship, Contact Contact) DrawTarget(BattleState state, ShipState shooter, ShipState target, Contact contact,
        ContactTable table, int shot, BattleJournal journal)
    {
        if (!InStack(target)) return (target, contact);
        var others = state.Ships
            .Where(s => s.Id != target.Id && s.Side == target.Side && s.Hex == target.Hex && InStack(s))
            .Select(s => (Ship: s, Contact: table.Find(s.Id.Value)))
            .Where(x => x.Contact is { Level: > ContactLevel.None } c && !c.IsGhost(state.Impulse))
            .OrderBy(x => x.Ship.Id.Value)
            .ToList();
        if (others.Count == 0) return (target, contact);
        if (Rng.Below(state.Seed, DrawPurpose.StackTarget, state.Impulse, shooter.Id.Value, 2 * shot, 3) < KeepThirds) return (target, contact);
        double total = others.Sum(x => x.Ship.Mass);
        double pick = Rng.Uniform(state.Seed, DrawPurpose.StackTarget, state.Impulse, shooter.Id.Value, 2 * shot + 1) * total;
        var chosen = others[^1];
        foreach (var x in others)
        {
            if (pick < x.Ship.Mass) { chosen = x; break; }
            pick -= x.Ship.Mass;
        }
        journal.Add(state.Impulse, "Fire", "StackDiverted", shooter.Id.Value, chosen.Ship.Id.Value, null, target.Id.Value);
        return (chosen.Ship, chosen.Contact!);
    }

    private static bool InStack(ShipState ship) => ship.Status == ShipStatus.Active && !ship.Design.IsStation;
}
