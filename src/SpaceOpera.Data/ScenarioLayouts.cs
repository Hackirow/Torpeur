namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>
/// Mises en place d'un scénario de référence (fil TEST, P1 validée par JB le 21/12) : chaque scénario se mesure sur
/// plusieurs mises en place et l'on retient la moyenne, pour ne pas régler sur un effet de géométrie.
/// Une escadre étant un pion qui part de l'hexagone de son premier vaisseau (n° 1362, 1385), l'écart entre vaisseaux
/// d'une même escadre ne joue pas : ce qui change le combat est le décalage latéral entre les pions des deux camps.
/// Retenu (CODE) : la variante décale le camp arrivant (celui de l'émersion, sinon le camp 0) perpendiculairement à
/// l'axe qui joint les deux camps, avec sa zone d'émersion et ses points de passage ; les stations ne bougent pas.
/// </summary>
public static class ScenarioLayouts
{
    /// <summary>Décalage latéral par défaut entre deux mises en place, en cases.</summary>
    public const double DefaultSpread = 10;

    /// <summary>
    /// Décalages des <paramref name="count"/> mises en place, centrés sur la mise en place du fichier :
    /// 3 → −s, 0, +s ; 2 → −s/2, +s/2 ; 1 → 0.
    /// </summary>
    public static IReadOnlyList<double> Offsets(int count, double spread = DefaultSpread)
    {
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), "au moins une mise en place");
        return [.. Enumerable.Range(0, count).Select(i => (i - (count - 1) / 2.0) * spread)];
    }

    /// <summary>Le scénario avec le camp arrivant décalé latéralement de <paramref name="offset"/> cases.</summary>
    public static ScenarioDef Shifted(Catalog catalog, ScenarioDef scenario, double offset)
    {
        if (offset == 0) return scenario;
        int mover = scenario.Emergence?.Side ?? 0;
        Vec2 Lead(Func<ScenarioSquadron, bool> pick)
        {
            var leads = scenario.Squadrons.Where(pick).Select(q => q.Ships[0].Position).ToList();
            return leads.Count == 0 ? default : new Vec2(leads.Average(p => p.X), leads.Average(p => p.Y));
        }
        Vec2 axis = Lead(q => q.Side != mover) - Lead(q => q.Side == mover);
        double length = axis.Length;
        // Camps confondus : on décale le long de +Y.
        Vec2 normal = length < 1e-9 ? new Vec2(0, 1) : new Vec2(-axis.Y / length, axis.X / length);
        Vec2 shift = normal * offset;
        var squadrons = scenario.Squadrons.Select(q => q.Side != mover ? q : q with
        {
            Waypoints = [.. q.Waypoints.Select(w => w + shift)],
            Ships = [.. q.Ships.Select(s => catalog.Designs[s.Design].IsStation ? s : s with { Position = s.Position + shift })],
        }).ToList();
        string sign = offset > 0 ? "+" : "";
        return scenario with
        {
            Id = $"{scenario.Id}.L{sign}{offset.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}",
            Emergence = scenario.Emergence is { } e && e.Side == mover ? e with { Center = e.Center + shift } : scenario.Emergence,
            Squadrons = squadrons,
        };
    }
}
