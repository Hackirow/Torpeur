namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>
/// Réglages d'un tempérament sur la carte (n° 1927, 1928, 1955, 2047) ; valeurs de départ, à équilibrer.
/// </summary>
/// <param name="UnlocatedOdds">Chances quand un adversaire est possible mais pas localisé.</param>
/// <param name="WantedAdvantage">Avantage perçu voulu pour engager un adversaire localisé.</param>
/// <param name="ReservePercent">Part de la valeur militaire qui reste dans la constellation de la capitale.</param>
/// <param name="MaxObjectives">Objectifs poursuivis à la fois.</param>
/// <param name="Bias">+1 : surévalue l'adversaire ; −1 : le sous-évalue (n° 771).</param>
/// <param name="DelayWeight">
/// Horizon (n° 2047) : poids du délai dans la note d'un objectif. La préférence prend le reste des 30 % que les deux se
/// partagent. Une nation qui vise loin accepte un long trajet ; une nation pressée le compte cher.
/// </param>
public sealed record TemperSettings(int UnlocatedOdds, int WantedAdvantage, double ReservePercent, int MaxObjectives,
    int HomePreference, int AwayPreference, int Bias, int DelayWeight)
{
    public static TemperSettings Of(NationTemper temper) => temper switch
    {
        NationTemper.Prudent => new(50, 65, 50, 1, 100, 0, 1, 5),
        NationTemper.Aggressive => new(100, 35, 0, 3, 0, 100, -1, 25),
        NationTemper.Balanced => new(75, 50, 100.0 / 3, 2, 50, 50, 0, 15),
        // La chaotique n'a pas de valeurs à elle : elle prend celles de son humeur (Nation.Judgement).
        _ => throw new ArgumentOutOfRangeException(nameof(temper), temper, "Ce tempérament n'a pas de réglages propres."),
    };
}

/// <summary>Objectif candidat et ses quatre notes sur 100 (n° 1927). Le poids du délai vient du tempérament (n° 2047).</summary>
public sealed record StrategicCandidate(ObjectiveKind Kind, StarSystem Place, int Value, int Odds, int Delay, int Preference, int DelayWeight)
{
    /// <summary>Poids de la valeur et des chances, puis celui que délai et préférence se partagent ; leur somme fait 100.</summary>
    public const int ValueWeight = 30, OddsWeight = 40, HorizonWeight = 30;

    public double Score => (ValueWeight * Value + OddsWeight * Odds + DelayWeight * Delay + (HorizonWeight - DelayWeight) * Preference) / 100.0;
}

/// <summary>Ordre donné à une force : rejoindre un système (null : rester), à partir d'un cycle, avec une règle d'engagement.</summary>
public sealed record ForceOrder(string Force, string? Destination, long DepartAt, Engagement Engagement);

/// <summary>
/// Attaque décidée (n° 2057) : des forces envoyées ou engagées en feu libre. Une riposte n'est pas une attaque.
/// </summary>
/// <param name="Perceived">Avantage perçu de toutes les forces promises au lieu, ensemble ; 100 si personne n'y est vu.</param>
/// <param name="Wanted">Avantage que le tempérament demande pour engager.</param>
public sealed record StrategicAttack(StarSystem Place, int Perceived, int Wanted);

/// <summary>Décision d'une nation : candidats classés, objectifs retenus, ceux qui attendent des moyens, ordres et attaques.</summary>
public sealed record StrategicDecision(IReadOnlyList<StrategicCandidate> Ranked, IReadOnlyList<StrategicCandidate> Retained,
    IReadOnlyList<StrategicCandidate> Waiting, IReadOnlyList<ForceOrder> Orders, IReadOnlyList<StrategicAttack> Attacks);

/// <summary>
/// Décision d'une nation synthétique sur la carte (n° 1926 à 1928), en trois temps :
/// <list type="number">
/// <item>lister les objectifs possibles et les noter ; un objectif suicidaire est écarté ;</item>
/// <item>retenir les meilleurs, autant que le tempérament le permet ; on ne change que pour 10 points de mieux ;</item>
/// <item>servir le meilleur d'abord, par la plus petite force qui atteint l'avantage voulu. Si aucune n'y suffit,
/// l'objectif attend : pas de renforts au compte-gouttes. Les forces promises au même lieu arrivent ensemble.</item>
/// </list>
/// Elle ne lit que la <see cref="NationView"/> et ne tire aucun nombre au hasard : même vue, même décision.
/// </summary>
public sealed class StrategicMind(Catalog catalog)
{
    /// <summary>Marge d'un objectif en cours sur un rival (n° 1927).</summary>
    public const int ChangeMargin = 10;
    /// <summary>Âge, en cycles, au-delà duquel ce qu'on a vu ne compte plus : deux shifts (Retenu CODE).</summary>
    public const int MemoryCycles = 20;
    /// <summary>Valeur d'un lieu (n° 1927).</summary>
    public const int WildValue = 50, SharedBonus = 25, CapitalValue = 100, ProvinceValue = 60;
    /// <summary>Points de délai perdus par cycle de trajet.</summary>
    public const int DelayPerCycle = 5;
    /// <summary>Forces examinées ensemble au plus, pour borner le nombre de réunions possibles : les plus proches d'abord.</summary>
    public const int MaxPool = 10;

    /// <summary>Tolérance d'arrondi : un tiers de trois forces égales doit bien en laisser partir deux.</summary>
    private const double Rounding = 1e-6;

    private readonly ProfileBook _book = ProfileBook.From(catalog);

    public StrategicDecision Decide(NationView view)
    {
        var settings = TemperSettings.Of(view.Temper);
        var strength = view.Forces.ToDictionary(f => f.Id, Measure, StringComparer.Ordinal);

        // 1. Lister et noter. À note égale, l'ordre des systèmes de la situation.
        bool Held(StrategicCandidate c) => view.Current.Any(o => o.System == c.Place.Id);
        var ranked = view.Systems.Select(s => Assess(view, settings, strength, s)).OfType<StrategicCandidate>()
            .OrderByDescending(c => c.Score + (Held(c) ? ChangeMargin : 0)).ToList();

        // 2. Retenir.
        var retained = ranked.Take(settings.MaxObjectives).ToList();

        // 3. Servir, le meilleur d'abord.
        var free = view.Forces.Where(f => !f.IsUnderway).ToList();
        double away = view.Forces.Where(f => f.IsUnderway && IsAway(view, f.Destination!)).Sum(f => strength[f.Id].Value);
        double awayLimit = strength.Values.Sum(s => s.Value) * (100 - settings.ReservePercent) / 100;
        var orders = new List<ForceOrder>();
        var waiting = new List<StrategicCandidate>();
        var attacks = new List<StrategicAttack>();
        foreach (var objective in retained)
        {
            string place = objective.Place.Id;
            var coming = view.Forces.Where(f => f.Destination == place).ToList();
            double room = IsAway(view, place) ? awayLimit - away : double.MaxValue;
            if (GroupFor(view, settings, strength, objective, coming, free, room) is not { } group)
            {
                waiting.Add(objective);
                continue;
            }
            // Les forces promises au même lieu partent pour arriver au même cycle (n° 1928).
            int Travel(OwnForce f) => view.CyclesBetween(f.Location!, place, f.DiveSpeed);
            int last = group.Select(Travel).Concat(coming.Select(f => f.CyclesLeft)).DefaultIfEmpty(0).Max();
            var engagement = EngagementFor(view, objective);
            if (engagement == Engagement.Free && group.Count > 0)
            {
                var foreigners = ForeignersAt(view, place);
                int perceived = foreigners.Count == 0 ? 100 : Advantage(group.Concat(coming), strength, foreigners, settings.Bias);
                attacks.Add(new StrategicAttack(objective.Place, perceived, settings.WantedAdvantage));
            }
            foreach (var force in group)
            {
                int travel = Travel(force);
                // Déjà sur place, elle n'ouvre pas le feu seule : les renforts qui arrivent lèveront le contact pour tous.
                bool waits = travel == 0 && last > 0;
                orders.Add(new ForceOrder(force.Id, travel == 0 ? null : place, view.Cycle + last - travel,
                    waits ? Engagement.ReturnFire : engagement));
                free.Remove(force);
                if (IsAway(view, place)) away += strength[force.Id].Value;
            }
        }

        foreach (var force in free) orders.Add(Hold(view, settings, force));
        return new StrategicDecision(ranked, retained, waiting, orders, attacks);
    }

    /// <summary>Objectif possible dans un système, noté ; null s'il n'y en a pas, si nul ne peut y aller ou s'il est suicidaire.</summary>
    private StrategicCandidate? Assess(NationView view, TemperSettings settings, Dictionary<string, ForceStrength> strength, StarSystem place)
    {
        var foreigners = ForeignersAt(view, place.Id);
        if (KindOf(view, place, foreigners.Count > 0) is not { } kind) return null;

        // Qui peut y aller : une force à quai, ou déjà en route vers ce lieu ; pour coloniser, avec un vaisseau colonial.
        var able = view.Forces.Where(f => (!f.IsUnderway || f.Destination == place.Id) && (kind != ObjectiveKind.Colonise || f.ColonyShips > 0)).ToList();
        if (able.Count == 0) return null;
        int cycles = able.Min(f => f.IsUnderway ? f.CyclesLeft : view.CyclesBetween(f.Location!, place.Id, f.DiveSpeed));

        bool shared = view.Systems.Any(s => s.Constellation == place.Constellation && s.Owner is { } owner && owner != view.Nation);
        int odds;
        if (foreigners.Count > 0)
        {
            var all = view.Forces.Where(f => !f.IsUnderway || f.Destination == place.Id);
            odds = Advantage(all, strength, foreigners, settings.Bias);
            if (odds < NationAi.SuicidalAdvantage) return null;
        }
        else odds = shared || RecentSightings(view).Any(s => SystemOf(view, s.System).Constellation == place.Constellation) ? settings.UnlocatedOdds : 100;

        int value = place.Id == view.Capital.Id ? CapitalValue
            : place.Owner == view.Nation ? ProvinceValue
            : WildValue + (shared ? SharedBonus : 0);
        return new StrategicCandidate(kind, place, value, odds, Math.Max(0, 100 - DelayPerCycle * cycles),
            IsAway(view, place.Id) ? settings.AwayPreference : settings.HomePreference, settings.DelayWeight);
    }

    /// <summary>
    /// Ce qu'une nation peut vouloir d'un système. Une province ne se défend que si une force étrangère y est vue ;
    /// un système sauvage se reconnaît quand on ne l'a pas vu depuis deux shifts (Retenu CODE).
    /// </summary>
    private static ObjectiveKind? KindOf(NationView view, StarSystem place, bool foreigners)
    {
        if (place.Owner == view.Nation) return foreigners ? ObjectiveKind.Defend : null;
        if (!place.IsWild) return null;
        if (view.OwnColonies.Contains(place.Id)) return ObjectiveKind.Defend;
        if (view.KnownColonies.FirstOrDefault(c => c.System == place.Id) is { } colony)
            return view.IsAlly(colony.Nation) ? null : ObjectiveKind.Contest;
        if (view.Forces.Any(f => f.ColonyShips > 0)) return ObjectiveKind.Colonise;
        return view.LastSeen(place.Id) is { } seen && view.Cycle - seen <= MemoryCycles ? null : ObjectiveKind.Scout;
    }

    /// <summary>
    /// Plus petite réunion de forces libres qui suffit, avec celles déjà en route ; liste vide si celles-ci suffisent
    /// seules, null si rien ne suffit. À valeur égale : la plus proche, puis la moins chargée en vaisseaux coloniaux inutiles.
    /// </summary>
    private IReadOnlyList<OwnForce>? GroupFor(NationView view, TemperSettings settings, Dictionary<string, ForceStrength> strength,
        StrategicCandidate objective, List<OwnForce> coming, List<OwnForce> free, double room)
    {
        string place = objective.Place.Id;
        var foreigners = ForeignersAt(view, place);
        bool Enough(IReadOnlyList<OwnForce> group)
        {
            var all = group.Concat(coming).ToList();
            if (all.Count == 0 || group.Sum(f => strength[f.Id].Value) > room + Rounding) return false;
            if (objective.Kind == ObjectiveKind.Colonise && all.All(f => f.ColonyShips == 0)) return false;
            return foreigners.Count == 0 || Advantage(all, strength, foreigners, settings.Bias) >= settings.WantedAdvantage;
        }
        if (Enough([])) return [];

        var pool = free.Select(f => (Force: f, Cycles: view.CyclesBetween(f.Location!, place, f.DiveSpeed)))
            .OrderBy(x => x.Cycles).Take(MaxPool).ToList();
        IReadOnlyList<OwnForce>? best = null;
        (double Value, int Cycles, int Colony) bestKey = default;
        for (int mask = 1; mask < 1 << pool.Count; mask++)
        {
            var picked = pool.Where((_, i) => (mask & 1 << i) != 0).ToList();
            var group = picked.Select(x => x.Force).ToList();
            var key = (group.Sum(f => strength[f.Id].Value), picked.Max(x => x.Cycles), objective.Kind == ObjectiveKind.Colonise ? 0 : group.Sum(f => f.ColonyShips));
            if (best is not null && key.CompareTo(bestKey) >= 0 || !Enough(group)) continue;
            (best, bestKey) = (group, key);
        }
        return best;
    }

    /// <summary>
    /// Feu libre pour disputer une colonie, ou face à une force étrangère dans un système sans propriétaire ; riposte
    /// ailleurs : on ne se bat pas pour une province (n° 1930). L'avantage voulu est déjà atteint, pertes comprises.
    /// </summary>
    private static Engagement EngagementFor(NationView view, StrategicCandidate objective) =>
        objective.Place.IsWild && (objective.Kind == ObjectiveKind.Contest || ForeignersAt(view, objective.Place.Id).Count > 0)
            ? Engagement.Free : Engagement.ReturnFire;

    /// <summary>
    /// Force sans objectif : elle attend au port, en riposte. À quai chez elle, elle y reste ; sinon elle rentre, à la
    /// capitale si la nation garde une réserve, à la province la plus proche sinon.
    /// </summary>
    private static ForceOrder Hold(NationView view, TemperSettings settings, OwnForce force)
    {
        bool home = view.Systems.Any(s => s.Id == force.Location && s.Owner == view.Nation);
        string? destination = null;
        if (settings.ReservePercent > 0 && IsAway(view, force.Location!)) destination = view.Capital.Id;
        else if (!home)
            destination = view.Systems.Where(s => s.Owner == view.Nation)
                .OrderBy(s => view.CyclesBetween(force.Location!, s.Id, force.DiveSpeed)).First().Id;
        return new ForceOrder(force.Id, destination, view.Cycle, Engagement.ReturnFire);
    }

    /// <summary>Hors de la constellation de la capitale : là, une force ne compte plus dans la réserve.</summary>
    private static bool IsAway(NationView view, string system) => SystemOf(view, system).Constellation != view.Capital.Constellation;

    private static StarSystem SystemOf(NationView view, string id) => view.Systems.First(s => s.Id == id);

    private static IEnumerable<Sighting> RecentSightings(NationView view) =>
        view.Sightings.Where(s => view.Cycle - s.Cycle <= MemoryCycles && !view.IsAlly(s.Nation));

    private static List<Sighting> ForeignersAt(NationView view, string system) => [.. RecentSightings(view).Where(s => s.System == system)];

    private sealed record ForceStrength(double Value, IReadOnlyList<(ClassProfile Profile, Readiness State)> Ships);

    /// <summary>Valeur militaire d'une force (points de ses vaisseaux) et l'état de chacun, avaries et soutes comprises.</summary>
    private ForceStrength Measure(OwnForce force)
    {
        var ships = force.Ships.Select(s => ShipBuilder.FromFleet(catalog, s, 0, 0, 0, Vec2.Zero, 0)).ToList();
        return new ForceStrength(ships.Sum(s => s.Points), [.. ships.Select(s => (_book.Of(s.Design.Id), ReadinessRules.Of(s, [])))]);
    }

    /// <summary>
    /// Avantage qu'une nation de ce tempérament perçoit quand ses vaisseaux font face à d'autres, déjà identifiés : la
    /// mesure de la décision, offerte aux bancs d'essai (n° 2057).
    /// </summary>
    public int PerceivedAdvantage(NationTemper temper, IEnumerable<Ship> own, IEnumerable<Ship> foreign) =>
        ForceBalance.Advantage(
            [.. own.Select(s => ShipBuilder.FromFleet(catalog, s, 0, 0, 0, Vec2.Zero, 0)).Select(s => (_book.Of(s.Design.Id), ReadinessRules.Of(s, [])))],
            [.. foreign.Select(s => (_book.Of(s.Design), NationAi.IdentifiedMargin))], TemperSettings.Of(temper).Bias);

    /// <summary>Avantage perçu (n° 1533) : les vaisseaux vus sont identifiés, avec la marge du n° 769.</summary>
    private int Advantage(IEnumerable<OwnForce> forces, Dictionary<string, ForceStrength> strength, List<Sighting> foreigners, int bias) =>
        ForceBalance.Advantage([.. forces.SelectMany(f => strength[f.Id].Ships)],
            [.. foreigners.SelectMany(s => s.Designs).Select(d => (_book.Of(d), NationAi.IdentifiedMargin))], bias);
}
