namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Data;

/// <summary>
/// Profil de valeur d'une classe (n° 730) : chaque axe est noté sur 100, la meilleure classe du catalogue valant 100.
/// Feu utile contre quatre cibles types (patrouilleur, escorteur, croiseur, parasites), résistance, mobilité,
/// détection, endurance, commandement.
/// </summary>
public sealed record ClassProfile(
    string DesignId,
    HullCategory Hull,
    int FireVsPatrol,
    int FireVsEscort,
    int FireVsCruiser,
    int FireVsParasites,
    int Resistance,
    int Mobility,
    int Detection,
    int Endurance,
    int Command)
{
    public IReadOnlyList<int> Axes =>
        [FireVsPatrol, FireVsEscort, FireVsCruiser, FireVsParasites, Resistance, Mobility, Detection, Endurance, Command];

    public static readonly IReadOnlyList<string> AxisNames =
        ["feu/patrouilleur", "feu/escorteur", "feu/croiseur", "feu/parasites", "résistance", "mobilité", "détection", "endurance", "commandement"];
}

/// <summary>
/// L'IA « lit le manuel » (n° 659, 730) : elle calcule les profils depuis le catalogue, sans rien mesurer en bataille.
/// Mesures brutes, Retenu (IA) à équilibrer, puis mises sur 100 par le meilleur du catalogue :
/// <list type="bullet">
/// <item>feu utile contre une coque : dégâts par impulse des armes directes et des lanceurs qui passent l'armure
/// moyenne de la catégorie visée ; contre les parasites : tirs d'interception par impulse, plus les chasseurs ;</item>
/// <item>résistance : cases × (1 + armure) de chaque secteur, plus la charge des boucliers ;</item>
/// <item>mobilité : accélération ; détection : force des senseurs ;</item>
/// <item>endurance : impulses de feu que tiennent les soutes (une classe qui ne tire que sans soute a la meilleure) ;</item>
/// <item>commandement : capacité de ses ponts.</item>
/// </list>
/// </summary>
public sealed class ProfileBook
{
    private readonly SortedDictionary<string, ClassProfile> _byDesign = new(StringComparer.Ordinal);
    private readonly SortedDictionary<HullCategory, ClassProfile> _byHull = [];

    public IReadOnlyCollection<ClassProfile> All => _byDesign.Values;
    public ClassProfile Of(string designId) => _byDesign[designId];
    /// <summary>Profil moyen d'une catégorie de coque : ce que vaut un contact classé sans être identifié (n° 743).</summary>
    public ClassProfile? Average(HullCategory hull) => _byHull.GetValueOrDefault(hull);
    /// <summary>Profil moyen du catalogue : ce que vaut un contact détecté dont on ne sait pas la catégorie (n° 769).</summary>
    public ClassProfile Unknown { get; private set; } = new("", HullCategory.Escort, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public static ProfileBook From(Catalog catalog)
    {
        var ships = catalog.Designs.Values.OrderBy(d => d.Id, StringComparer.Ordinal)
            .Select(d => ShipBuilder.Create(catalog, 0, 0, 0, d.Id, Vec2.Zero, 0)).ToList();
        int Armor(HullCategory hull)
        {
            var sectors = ships.Where(s => s.Design.Hull == hull).SelectMany(s => s.Design.Sectors.Values).ToList();
            return sectors.Count == 0 ? 0 : (int)Math.Round(sectors.Average(l => l.Armor));
        }
        int patrol = Armor(HullCategory.Patrol), escort = Armor(HullCategory.Escort), cruiser = Armor(HullCategory.Cruiser);

        var raw = ships.Select(s => new[]
        {
            FireVsHull(s, patrol), FireVsHull(s, escort), FireVsHull(s, cruiser), FireVsParasites(s),
            s.Design.Sectors.Values.Sum(l => (double)l.Cells * (1 + (double)l.Armor / BaseScale.Factor))
                + ShipState.ShieldSides.Sum(s.ShieldOf) / (double)BaseScale.Factor,
            SideAi.MaxAcceleration(s),
            s.Components.Sum(m => m.Def.EffectsOf<Sensor>().Sum(e => e.Strength)),
            EnduranceImpulses(s),
            s.Components.Sum(m => (double)m.Def.EffectsOf<Command>().Sum(e => e.CrewCapacity)),
        }).ToList();
        // Sans soute à vider, l'endurance est celle de la meilleure classe à soutes.
        double longest = raw.Select(r => r[7]).Where(double.IsFinite).DefaultIfEmpty(0).Max();
        foreach (var r in raw.Where(r => !double.IsFinite(r[7]))) r[7] = longest;
        var best = Enumerable.Range(0, 9).Select(i => raw.Max(r => r[i])).ToArray();

        var book = new ProfileBook();
        for (int n = 0; n < ships.Count; n++)
        {
            var a = Enumerable.Range(0, 9).Select(i => best[i] <= 0 ? 0 : (int)Math.Round(100 * raw[n][i] / best[i])).ToArray();
            book._byDesign[ships[n].Design.Id] = new ClassProfile(ships[n].Design.Id, ships[n].Design.Hull,
                a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8]);
        }
        foreach (var group in book._byDesign.Values.GroupBy(p => p.Hull))
        {
            var a = Enumerable.Range(0, 9).Select(i => (int)Math.Round(group.Average(p => p.Axes[i]))).ToArray();
            book._byHull[group.Key] = new ClassProfile("", group.Key, a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8]);
        }
        if (book._byDesign.Count > 0)
        {
            var a = Enumerable.Range(0, 9).Select(i => (int)Math.Round(book._byDesign.Values.Average(p => p.Axes[i]))).ToArray();
            book.Unknown = new ClassProfile("", HullCategory.Escort, a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8]);
        }
        return book;
    }

    /// <summary>Tirs ou salves par impulse, en moyenne : une arme à cadence lente ne tire qu'un impulse sur (1 + attente).</summary>
    private static double Rate(WeaponDef w) => (double)w.ShotsPerImpulse / (1 + w.ImpulsesBetweenSalvos);

    private static double FireVsHull(ShipState ship, int armor) =>
        ship.Components.Where(m => m.Weapon is not null).Sum(m => m.Missile is { } missile
            ? Rate(m.Weapon!) * missile.Accuracy * Damage.AfterArmor(missile.HullDestruction, armor, missile.Penetration)
            : m.Weapon!.IsShortRange ? 0
            : Rate(m.Weapon) * m.Weapon.Accuracy * Damage.AfterArmor(m.Weapon.HullDestruction, armor, m.Weapon.Penetration))
        + ship.Hangar.Where(h => h.Def.Role == ParasiteRole.Bomber).Sum(h => h.Ready * h.Weapons.Sum(w =>
            Rate(w) * w.Accuracy * Damage.AfterArmor(w.HullDestruction, armor, w.Penetration)));

    private static double FireVsParasites(ShipState ship) =>
        ship.Components.Where(m => m.Weapon is { CanIntercept: true }).Sum(m => Rate(m.Weapon!) * m.Weapon!.Accuracy)
        + ship.Hangar.Where(h => h.Def.Role == ParasiteRole.Fighter).Sum(h => h.Ready * h.Weapons.Sum(w => Rate(w) * w.Accuracy));

    /// <summary>Impulses de feu continu avant la première soute vide ; infini si aucune arme ne puise dans une soute.</summary>
    private static double EnduranceImpulses(ShipState ship)
    {
        double impulses = double.PositiveInfinity;
        foreach (var kind in new[] { StockKind.Ammo, StockKind.Ordnance })
        {
            double use = ship.Components.Where(m => m.Weapon is not null).Sum(m => kind == StockKind.Ordnance
                ? (m.Missile is { } missile ? Rate(m.Weapon!) * missile.Ordnance : 0)
                : m.Missile is null ? Rate(m.Weapon!) * m.Weapon!.AmmoPerShot : 0);
            if (use <= 0) continue;
            double stock = ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(e => e.Kind == kind)).Sum(m => m.Stock);
            impulses = Math.Min(impulses, stock / use);
        }
        return impulses;
    }
}
