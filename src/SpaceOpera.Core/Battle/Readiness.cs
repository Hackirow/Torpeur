namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;

/// <summary>
/// État des capacités d'un vaisseau ou d'une formation (n° 759, 764) : trois jauges sur 100, comparées à l'état neuf.
/// Seuils communs 50, 25 et 5 (n° 562).
/// </summary>
public readonly record struct Readiness(int Offense, int Defense, int Maneuver)
{
    public static readonly Readiness None = new(0, 0, 0);
}

/// <summary>
/// Calcul des jauges (n° 764, Retenu IA à équilibrer). Les mêmes règles servent au joueur et à l'IA (n° 727).
/// <list type="bullet">
/// <item>Offensive : rendement de chaque arme, multiplié par ce qui reste de sa soute (munitions ou ordonnance),
/// pondéré par les points du module ; les chasseurs et bombardiers comptent par leur effectif restant.</item>
/// <item>Défensive : moyenne de la structure restante, du rendement des déflecteurs et de la charge des boucliers.</item>
/// <item>Manœuvre : moyenne de la poussée et des senseurs restants. Le distorpeur ne compte pas en combat (n° 759).</item>
/// </list>
/// </summary>
public static class ReadinessRules
{
    public const int Steady = 50, Weak = 25, Spent = 5;

    /// <summary>Jauges d'un vaisseau ; <paramref name="swarms"/> : les sorties en vol, pour compter ses parasites dehors.</summary>
    public static Readiness Of(ShipState ship, IEnumerable<SwarmState> swarms)
    {
        if (ship.Status != ShipStatus.Active) return Readiness.None;
        return new Readiness(Offense(ship, swarms), Defense(ship), Maneuver(ship));
    }

    /// <summary>
    /// Jauges d'une formation : moyenne de celles de ses vaisseaux, pondérée par leur valeur en points. Un vaisseau
    /// perdu ou sorti compte pour zéro.
    /// </summary>
    public static Readiness Of(IReadOnlyCollection<ShipState> ships, IEnumerable<SwarmState> swarms)
    {
        long points = ships.Sum(s => (long)Math.Max(1, s.Points));
        if (points == 0) return Readiness.None;
        var flying = swarms.ToList();
        long offense = 0, defense = 0, maneuver = 0;
        foreach (var ship in ships)
        {
            var r = Of(ship, flying);
            int weight = Math.Max(1, ship.Points);
            offense += (long)r.Offense * weight;
            defense += (long)r.Defense * weight;
            maneuver += (long)r.Maneuver * weight;
        }
        return new Readiness((int)(offense / points), (int)(defense / points), (int)(maneuver / points));
    }

    private static int Offense(ShipState ship, IEnumerable<SwarmState> swarms)
    {
        long weight = 0, value = 0;
        foreach (var module in ship.Components.Where(m => m.Weapon is not null))
        {
            int w = Math.Max(1, module.Def.Points);
            weight += w;
            value += (long)w * module.EfficiencyPercent * StockPercent(ship, module) / 100;
        }
        foreach (var entry in ship.Hangar.Where(h => h.Def.Role is ParasiteRole.Fighter or ParasiteRole.Bomber))
        {
            int complement = ship.Design.Hangar?.GetValueOrDefault(entry.Def.Id) ?? 0;
            if (complement == 0) continue;
            int left = entry.Ready + entry.Rearming.Count
                + swarms.Where(s => s.Carrier == ship.Id && s.Parasite?.Id == entry.Def.Id).Sum(s => s.Count);
            int w = Math.Max(1, entry.Def.Points) * complement;
            weight += w;
            value += (long)w * 100 * Math.Min(left, complement) / complement;
        }
        return weight == 0 ? 0 : (int)(value / weight);
    }

    /// <summary>Reste de la soute dont l'arme dépend, en % de la capacité d'origine ; 100 pour une arme sans soute.</summary>
    private static int StockPercent(ShipState ship, ComponentState weapon)
    {
        StockKind? kind = weapon.Missile is not null ? StockKind.Ordnance
            : weapon.Weapon!.AmmoPerShot > 0 ? StockKind.Ammo : null;
        if (kind is not { } k) return 100;
        int capacity = 0, stock = 0;
        foreach (var store in ship.Components)
        {
            int cap = store.Def.EffectsOf<Storage>().Where(e => e.Kind == k).Sum(e => e.Capacity);
            capacity += cap;
            if (cap > 0 && store.Functional) stock += store.Stock;
        }
        return capacity == 0 ? 0 : Math.Min(100, 100 * stock / capacity);
    }

    private static int Defense(ShipState ship)
    {
        int cells = ship.Design.Cells;
        int structure = cells == 0 ? 100 : 100 * Math.Max(0, cells - ship.DestroyedCells.Values.Sum()) / cells;
        var deflectors = ship.Components.Where(m => m.Def.EffectsOf<Shield>().Any()).ToList();
        if (deflectors.Count == 0) return structure;
        int capacity = deflectors.Sum(m => m.Def.EffectsOf<Shield>().Sum(s => s.Stock));
        int charge = capacity == 0 ? 0 : Math.Min(100, 100 * ShipState.ShieldSides.Sum(ship.ShieldOf) / capacity);
        int working = (int)deflectors.Average(m => m.EfficiencyPercent);
        return (structure + working + charge) / 3;
    }

    private static int Maneuver(ShipState ship)
    {
        var parts = new List<int>(2);
        if (Share(ship, m => m.Def.EffectsOf<Thrust>().Sum(t => (double)t.Amount)) is { } thrust) parts.Add(thrust);
        if (Share(ship, m => m.Def.EffectsOf<Sensor>().Sum(s => s.Strength)) is { } sensors) parts.Add(sensors);
        return parts.Count == 0 ? 0 : (int)parts.Average();
    }

    /// <summary>Part restante d'une capacité portée par des modules, en % de l'état neuf ; null si le modèle n'en a pas.</summary>
    private static int? Share(ShipState ship, Func<ComponentState, double> amount)
    {
        double full = ship.Components.Sum(amount);
        if (full <= 0) return null;
        return (int)(100 * ship.Components.Sum(m => amount(m) * m.EfficiencyPercent / 100) / full);
    }
}
