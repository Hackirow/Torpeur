namespace SpaceOpera.Data;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

/// <summary>Échelle d'un scénario du banc (n° 1656) : l'escadre, le groupe (3 escadres), la force (2 groupes).</summary>
public enum BenchScale { Escadre, Groupe, Force }

/// <summary>
/// Banc de scénarios tactiques (n° 1654-1656) : les figures X, X direct, V, T et M, jouées à l'échelle de l'escadre,
/// du groupe et de la force, sous les quatre combinaisons de tempérament des commandants (n° 1649).
/// Retenu (CODE), avec le fil TEST : le groupe aligne 3 copies de chaque escadre du scénario de base, la force 6
/// (2 groupes de 3) ; les copies sont espacées latéralement, perpendiculairement à l'axe des deux camps.
/// </summary>
public static class FigureBench
{
    /// <summary>Écart latéral entre deux copies d'une escadre, en cases.</summary>
    public const double CopySpacing = 60;

    /// <summary>Figures du banc et leur scénario de base, dans l'ordre du n° 1654.</summary>
    public static readonly IReadOnlyList<(string Tag, string Scenario)> Figures =
    [
        ("X", "pyramide.x"), ("Xd", "pyramide.x-direct"), ("V", "pyramide.v"), ("T", "pyramide.t"), ("M", "pyramide.m"),
    ];

    /// <summary>
    /// Mesures à cible (n° 1704) : scénarios joués tels quels, déjà composés à leur échelle. La barre en T (n° 1686) se mesure
    /// au groupe, 6 cuirassés contre 11 croiseurs ; la figure T du banc (3 contre 6) reste un repère sans cible.
    /// </summary>
    public static readonly IReadOnlyList<(string Scale, string Tag, string Scenario)> Measures = [("groupe", "T6v11", "pyramide.t.groupe")];

    /// <summary>Scénarios de rôle (n° 1656) : écran et escorte, raid.</summary>
    public static readonly IReadOnlyList<string> Roles = ["role.escorte", "role.raid"];

    public static int CopiesOf(BenchScale scale) => scale switch
    {
        BenchScale.Groupe => 3,
        BenchScale.Force => 6,
        _ => 1,
    };

    /// <summary>
    /// Le scénario à l'échelle demandée : chaque escadre est copiée, les copies décalées latéralement autour de
    /// l'original (points de passage compris) ; les identifiants d'escadre sont renumérotés.
    /// </summary>
    public static ScenarioDef Scaled(ScenarioDef scenario, BenchScale scale)
    {
        int copies = CopiesOf(scale);
        if (copies == 1) return scenario;
        Vec2 Lead(int side)
        {
            var leads = scenario.Squadrons.Where(q => q.Side == side).Select(q => q.Ships[0].Position).ToList();
            return leads.Count == 0 ? default : new Vec2(leads.Average(p => p.X), leads.Average(p => p.Y));
        }
        Vec2 axis = Lead(1) - Lead(0);
        double length = axis.Length;
        Vec2 normal = length < 1e-9 ? new Vec2(0, 1) : new Vec2(-axis.Y / length, axis.X / length);
        var squadrons = new List<ScenarioSquadron>();
        int id = 0;
        for (int c = 0; c < copies; c++)
        {
            Vec2 shift = normal * ((c - (copies - 1) / 2.0) * CopySpacing);
            foreach (var q in scenario.Squadrons)
                squadrons.Add(q with
                {
                    Id = id++,
                    Waypoints = [.. q.Waypoints.Select(w => w + shift)],
                    Ships = [.. q.Ships.Select(s => s with { Position = s.Position + shift })],
                });
        }
        return scenario with { Id = $"{scenario.Id}.{scale.ToString().ToLowerInvariant()}", Squadrons = squadrons };
    }

    /// <summary>Le scénario avec un tempérament imposé aux commandants de chaque camp (n° 1649).</summary>
    public static ScenarioDef WithTemperaments(ScenarioDef scenario, Temperament side0, Temperament side1) => scenario with
    {
        Squadrons = [.. scenario.Squadrons.Select(q => q with
        {
            Commander = (q.Commander ?? new Commander()) with { Temperament = q.Side == 0 ? side0 : side1 },
        })],
    };

    /// <summary>Les quatre combinaisons de tempérament, camp 0 puis camp 1.</summary>
    public static readonly IReadOnlyList<(Temperament Side0, Temperament Side1)> TemperamentPairs =
    [
        (Temperament.Bold, Temperament.Bold), (Temperament.Bold, Temperament.Prudent),
        (Temperament.Prudent, Temperament.Bold), (Temperament.Prudent, Temperament.Prudent),
    ];
}
