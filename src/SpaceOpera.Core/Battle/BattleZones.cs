namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Geometry;

/// <summary>Force présente sur le plateau du système : sa case, la zone que sa mission demande et la portée de sa détection, en cases du plateau.</summary>
public sealed record ZoneForce(int Id, SideId Side, Hex Cell, int RequestedDiameter = BattleZones.DefaultDiameter, int DetectionDiameter = BattleZones.DefaultDiameter);

/// <summary>Forces qui livrent une même bataille, par identifiant croissant.</summary>
public sealed record BattleGroup(IReadOnlyList<int> Forces, bool Fights);

/// <summary>
/// Zone de bataille (n° 1833) : chaque force a une zone centrée sur sa case, de 3 cases du plateau de diamètre par
/// défaut, 5 ou 9 si sa mission le demande et si sa détection porte jusque-là. Les forces dont les zones se touchent,
/// de proche en proche, livrent une seule bataille dès qu'une paire y est ennemie (n° 1807). Une force qui veut éviter
/// le combat demande la zone minimale. Retenu (CODE) : deux zones se touchent quand leurs disques d'hexagones se
/// recouvrent ou sont voisins (distance ≤ rayon + rayon + 1).
/// Fonction pure : la scène du système l'appelle avant de charger les batailles.
/// </summary>
public static class BattleZones
{
    public const int DefaultDiameter = 3;
    public static readonly IReadOnlyList<int> Diameters = [3, 5, 9];

    /// <summary>Le plus grand diamètre permis qui ne dépasse ni la demande ni la détection ; 3 au minimum.</summary>
    public static int DiameterOf(ZoneForce force) =>
        Diameters.Where(d => d <= force.RequestedDiameter && d <= force.DetectionDiameter).DefaultIfEmpty(DefaultDiameter).Max();

    public static int RadiusOf(ZoneForce force) => (DiameterOf(force) - 1) / 2;

    public static bool Touch(ZoneForce a, ZoneForce b) => a.Cell.DistanceTo(b.Cell) <= RadiusOf(a) + RadiusOf(b) + 1;

    /// <summary>Regroupe les forces de proche en proche ; un groupe se bat s'il contient une paire de camps ennemis.</summary>
    public static IReadOnlyList<BattleGroup> Group(IReadOnlyList<ZoneForce> forces, SideRelations relations)
    {
        var ordered = forces.OrderBy(f => f.Id).ToList();
        var seen = new HashSet<int>();
        var groups = new List<BattleGroup>();
        foreach (var start in ordered)
        {
            if (!seen.Add(start.Id)) continue;
            var members = new List<ZoneForce> { start };
            for (int i = 0; i < members.Count; i++)
                foreach (var other in ordered)
                    if (!seen.Contains(other.Id) && Touch(members[i], other)) { seen.Add(other.Id); members.Add(other); }
            bool fights = members.Any(a => members.Any(b => a.Side != b.Side && relations.IsEnemy(a.Side, b.Side)));
            groups.Add(new BattleGroup([.. members.Select(m => m.Id).Order()], fights));
        }
        return groups;
    }
}
