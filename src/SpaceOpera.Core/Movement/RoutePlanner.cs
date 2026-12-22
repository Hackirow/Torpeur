namespace SpaceOpera.Core.Movement;

using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.State;

/// <summary>
/// Calcul d'un trajet (n° 1397, 1830). Dans une constellation, on plonge droit vers le système visé. D'une
/// constellation à l'autre, on plonge jusqu'à l'embouchure d'un tunnel, on saute, et ainsi de suite ; le chemin entre
/// constellations est le plus court en nombre de tunnels, à égalité le premier dans l'ordre de la situation.
/// La portée du distorpeur n'est pas encore comptée : toute plongée au sein d'une constellation est possible.
/// </summary>
public static class RoutePlanner
{
    /// <summary>Étapes de <paramref name="from"/> à <paramref name="to"/> ; liste vide si c'est le même système.</summary>
    public static IReadOnlyList<Leg> Plan(World world, string from, string to, int diveSpeed)
    {
        var start = world.System(from);
        var goal = world.System(to);
        var legs = new List<Leg>();
        if (start.Id == goal.Id) return legs;

        string constellation = start.Constellation;
        Hex position = start.Hex;
        foreach (var tunnel in TunnelsBetween(world, start.Constellation, goal.Constellation))
        {
            var near = tunnel.A.Constellation == constellation ? tunnel.A : tunnel.B;
            var far = tunnel.OtherEnd(constellation)!.Value;
            legs.Add(new Leg(LegKind.DiveToMouth, tunnel.Id, DiveCycles(position, near.Hex, diveSpeed)));
            legs.Add(new Leg(LegKind.Jump, tunnel.Id, tunnel.JumpCycles));
            constellation = far.Constellation;
            position = far.Hex;
        }
        legs.Add(new Leg(LegKind.DiveToSystem, goal.Id, DiveCycles(position, goal.Hex, diveSpeed)));
        return legs;
    }

    /// <summary>Durée d'une plongée : la distance en hexagones stellaires divisée par la vitesse, arrondie au-dessus.</summary>
    public static int DiveCycles(Hex from, Hex to, int diveSpeed)
    {
        int speed = Math.Max(1, diveSpeed);
        return Math.Max(1, (from.DistanceTo(to) + speed - 1) / speed);
    }

    /// <summary>Tunnels à emprunter, dans l'ordre, pour aller d'une constellation à une autre (parcours en largeur).</summary>
    private static List<Tunnel> TunnelsBetween(World world, string from, string to)
    {
        var path = new List<Tunnel>();
        if (from == to) return path;
        var cameBy = new Dictionary<string, Tunnel>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal) { from };
        var queue = new Queue<string>([from]);
        while (queue.Count > 0 && !seen.Contains(to))
        {
            string current = queue.Dequeue();
            foreach (var tunnel in world.TunnelsFrom(current))
            {
                string next = tunnel.OtherEnd(current)!.Value.Constellation;
                if (!seen.Add(next)) continue;
                cameBy[next] = tunnel;
                queue.Enqueue(next);
            }
        }
        if (!seen.Contains(to)) throw new InvalidOperationException($"aucun chemin de {from} à {to}");
        for (string at = to; at != from; at = cameBy[at].OtherEnd(at)!.Value.Constellation)
            path.Insert(0, cameBy[at]);
        return path;
    }
}
