namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

/// <summary>
/// Rotation des stations (n° 756, 758). Une station tourne par quarts de tour de 90°, grâce au moteur de son cœur ;
/// le pivot libre reste réservé aux vaisseaux. Un quart de tour dure masse ÷ puissance des moteurs vivants, arrondi au
/// impulse supérieur. Pendant la rotation, le moteur consomme son énergie (il n'avance que s'il est servi), les tirs de la
/// station ont un malus et le côté exposé perd son déflecteur, qui ne reprend qu'à la fin du quart de tour.
/// Sans moteur vivant, la station ne peut plus tourner. Valeurs Retenu CODE, à équilibrer.
/// </summary>
public static class StationRotation
{
    /// <summary>Malus de tir pendant la rotation, en points de pourcentage.</summary>
    public const int FirePenaltyPercent = 50;
    /// <summary>
    /// Part du stock de déflecteur utilisable sur le côté exposé pendant la rotation : aucune. Recalage des sièges sur le
    /// repère des 3 contre 1 (n° 711, 749) : le déflecteur ne reprend qu'à la fin du quart de tour.
    /// </summary>
    public const int ShieldSharePercent = 0;

    public static int DrivePower(ShipState ship) =>
        ship.Components.Where(m => m.Functional).Sum(m => m.Def.EffectsOf<StationDrive>().Sum(d => d.Power) * m.EfficiencyPercent / 100);

    /// <summary>Durée d'un quart de tour en impulses ; 0 si la station n'a plus de moteur.</summary>
    public static int QuarterTurnImpulses(ShipState ship)
    {
        int power = DrivePower(ship);
        return power <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(ship.Mass / power));
    }

    public static bool IsRotating(ShipState ship) => ship.RotationQuarters != 0;

    public static int FirePenalty(ShipState ship) => IsRotating(ship) ? FirePenaltyPercent : 0;

    /// <summary>Lance un quart de tour (+1 = sens direct, −1 = sens horaire) ; refusé hors station, en rotation ou sans moteur.</summary>
    public static bool Start(BattleState state, ShipState ship, int quarters, BattleJournal journal)
    {
        if (!ship.Design.IsStation || quarters is not (1 or -1) || IsRotating(ship) || QuarterTurnImpulses(ship) == 0) return false;
        ship.RotationQuarters = quarters;
        ship.RotationProgress = 0;
        journal.Add(state.Impulse, "Movement", "RotationStarted", ship.Id.Value, -1, null, quarters, QuarterTurnImpulses(ship));
        return true;
    }

    /// <summary>Phase 3 : un impulse de rotation si le moteur est servi ; au bout du quart de tour, le cap tourne de 90°.</summary>
    public static void Advance(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        foreach (var ship in ships.Where(IsRotating))
        {
            int impulses = QuarterTurnImpulses(ship);
            if (impulses == 0)
            {
                journal.Add(state.Impulse, "Movement", "RotationStopped", ship.Id.Value, -1, null, ship.RotationQuarters);
                ship.RotationQuarters = 0;
                continue;
            }
            if (!ship.Components.Any(m => m.Powered && m.Def.EffectsOf<StationDrive>().Any())) continue;
            if (++ship.RotationProgress < impulses) continue;
            ship.Heading = NormalizeRadians(ship.Heading + ship.RotationQuarters * Math.PI / 2);
            journal.Add(state.Impulse, "Movement", "RotationCompleted", ship.Id.Value, -1, null, ship.RotationQuarters,
                (int)Math.Round(ship.Heading * 180 / Math.PI));
            ship.RotationQuarters = 0;
            ship.RotationProgress = 0;
        }
    }

    /// <summary>
    /// Décision de l'officier (n° 758) : quand le côté exposé à la menace passe à l'orange (prudent) ou au rouge
    /// (audacieux), tourner d'un quart de tour vers le côté voisin le plus sain, s'il l'est davantage. 0 sinon.
    /// </summary>
    public static int Advice(ShipState ship, Vec2 threat, Temperament temperament, SectorConditionRule? rule = null)
    {
        if (!ship.Design.IsStation || IsRotating(ship) || QuarterTurnImpulses(ship) == 0) return 0;
        rule ??= new SectorConditionRule();
        var trigger = temperament == Temperament.Bold ? SectorCondition.Critical : SectorCondition.Damaged;
        double Share(double heading)
        {
            var side = Arcs.ExposedSector(ship.Position, heading, false, threat);
            int cells = ship.Design.Sectors.TryGetValue(side, out var layout) ? layout.Cells : 0;
            return cells == 0 ? 1 : (double)ship.DestroyedCells.GetValueOrDefault(side) / cells;
        }
        var exposed = Arcs.ExposedSector(ship.Position, ship.Heading, false, threat);
        int total = ship.Design.Sectors.TryGetValue(exposed, out var l) ? l.Cells : 0;
        if (rule.Of(ship.DestroyedCells.GetValueOrDefault(exposed), total) < trigger) return 0;
        double now = Share(ship.Heading);
        double plus = Share(ship.Heading + Math.PI / 2), minus = Share(ship.Heading - Math.PI / 2);
        if (Math.Min(plus, minus) >= now) return 0;
        return plus <= minus ? 1 : -1;
    }

    private static double NormalizeRadians(double angle) => Arcs.NormalizeDegrees(angle * 180 / Math.PI) * Math.PI / 180;
}
