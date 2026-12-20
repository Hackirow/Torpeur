namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

/// <summary>
/// Stacks (n° 1362) : un pion par hexagone ; plusieurs pions d'un même camp dans un même hexagone forment un stack,
/// dont toutes les unités ont la même orientation. Les salves et les escadrilles restent des pions à part (n° 1368).
/// Retenu (CODE) : un pion qui entre dans l'hexagone d'un stack prend la face des pions déjà présents ; si aucun ne
/// l'était, la face du plus petit identifiant. Le vecteur reste propre à chaque pion : deux pions aux vecteurs
/// différents se séparent à l'impulse suivant. Les stations, qui tournent par sixièmes de tour (n° 758), n'entrent
/// pas dans un stack. Le tirage de la cible dans un stack attend la réponse de JB (P97).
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

    private static bool InStack(ShipState ship) => ship.Status == ShipStatus.Active && !ship.Design.IsStation;
}
