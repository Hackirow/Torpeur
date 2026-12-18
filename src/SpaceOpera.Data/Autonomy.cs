using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

namespace SpaceOpera.Data;

/// <summary>
/// Autonomie d'un plan de classe, calculée depuis le catalogue (échelle des unités abstraites, n° 1198, 1200, 1201 ;
/// valeurs Retenu (CODE) avec TEST, rapport d'équilibrage n° 11). Chaque grandeur suppose que le stock ne sert qu'à elle.
/// <see cref="AutonomyLine.NetSorties"/> compte les sorties qui restent après un engagement de 3 cycles (60 steps, n° 1223) de générateur à pleine puissance.
/// <see cref="AutonomyLine.GeneratorSteps"/> suppose la pleine puissance : en bataille, le générateur brûle ce condensat impulse par impulse (<see cref="Energy"/>, n° 1232).
/// </summary>
public sealed record AutonomyLine(
    string DesignId,
    HullCategory Hull,
    int Ammo,
    int Ordnance,
    int Fuel,
    double? CannonImpulses,
    double? SalvosPerLauncher,
    double? FullSorties,
    double? NetSorties,
    double? GeneratorSteps);

public static class Autonomy
{
    /// <summary>Puissance d'un emplacement de générateur (n° 788).</summary>
    public const int PowerPerSlot = Energy.PowerPerSlot;

    /// <summary>Condensat brûlé par emplacement de générateur et par step à pleine puissance (rapport TEST n° 11). Le n° 1227 vise 10 cycles d'autonomie pour le croiseur : réservoirs recalés à la bascule des classes.</summary>
    public const int FuelPerSlotStep = Energy.FuelPerSlotStep;

    /// <summary>Condensat par step pour une puissance produite, au prorata.</summary>
    public static double FuelPerStep(double power) => power * FuelPerSlotStep / PowerPerSlot;

    /// <summary>Durée d'un engagement complet en steps (3 cycles, n° 1223), réservée au générateur avant de compter les sorties nettes.</summary>
    public const int EngagementSteps = 3 * UniversalClock.StepsPerCycle;

    public static IReadOnlyList<AutonomyLine> Of(Catalog catalog) =>
        [.. catalog.Designs.Values.OrderBy(d => d.Hull).ThenBy(d => d.Id, StringComparer.Ordinal).Select(d => Of(catalog, d.Id))];

    public static AutonomyLine Of(Catalog catalog, string designId)
    {
        var ship = ShipBuilder.Create(catalog, 0, 0, 0, designId, Vec2.Zero, 0);
        int Stock(StockKind kind) => ship.Components.Sum(m => m.Def.EffectsOf<Storage>().Where(e => e.Kind == kind).Sum(e => e.Capacity));
        int ammo = Stock(StockKind.Ammo), ordnance = Stock(StockKind.Ordnance), fuel = Stock(StockKind.Fuel);

        // Canons : munitions par impulse de feu continu, toutes pièces servies.
        double shells = ship.Components.Where(m => m.Weapon is not null && m.Missile is null)
            .Sum(m => (double)m.Weapon!.ShotsPerImpulse / (1 + m.Weapon.ImpulsesBetweenSalvos) * m.Weapon.AmmoPerShot);
        // Lanceurs : une salve = un missile par lanceur.
        int salvo = ship.Components.Where(m => m.Missile is not null).Sum(m => m.Missile!.Ordnance * m.Weapon!.ShotsPerImpulse);
        // Parasites : une sortie complète = tout le groupe embarqué.
        int sortie = ship.Hangar.Sum(h => h.Def.FuelPerSortie * h.Def.BaySlots * h.Ready);
        double burn = FuelPerStep(ship.Components.Sum(m => m.Def.EffectsOf<EnergyProduction>().Sum(e => e.Amount)));

        return new AutonomyLine(designId, ship.Design.Hull, ammo, ordnance, fuel,
            shells > 0 ? ammo / shells : null,
            salvo > 0 ? (double)ordnance / salvo : null,
            sortie > 0 ? (double)fuel / sortie : null,
            sortie > 0 ? Math.Max(0, fuel - burn * EngagementSteps) / sortie : null,
            burn > 0 && fuel > 0 ? fuel / burn : null);
    }
}
