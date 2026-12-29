namespace SpaceOpera.Bench;

using SpaceOpera.Ai;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>Bilan d'une partie : provinces et valeur des forces de A et de B, leviers utilisés.</summary>
/// <param name="Winner">0 : A, 1 : B, null : égalité.</param>
/// <param name="Choices">Suite des objectifs choisis, avec leur cycle : deux parties qui ont la même sont la même partie.</param>
public sealed record GameResult(NationTemper A, NationTemper B, int Seed, int? Winner, int ProvincesA, int ProvincesB,
    int ValueA, int ValueB, IReadOnlySet<string> Levers, string Choices)
{
    /// <summary>Rang de la place des systèmes sauvages mobiles (data/trials.json).</summary>
    public int Place { get; init; }
    /// <summary>Camp qui a reçu une force de plus : 0 pour A, 1 pour B ; null hors de cette situation d'essai.</summary>
    public int? Favoured { get; init; }
    /// <summary>Ce que A, puis B, ont fait de leurs forces (n° 2057).</summary>
    public Conduct ConductA { get; init; } = new();
    public Conduct ConductB { get; init; } = new();
}

/// <summary>Conduite d'une nation pendant une partie : de quoi repérer les attaques perdues d'avance et le « tout sur un coup » (n° 2057).</summary>
/// <param name="Attacks">Attaques lancées.</param>
/// <param name="Rash">Parmi elles, celles lancées sous l'avantage perçu voulu : un défaut de décision.</param>
/// <param name="Overtaken">Batailles ouvertes sous l'avantage voulu : la situation a changé en route, ce n'est pas un défaut.</param>
/// <param name="HalfLost">A perdu plus de la moitié de sa valeur militaire en une seule bataille.</param>
public sealed record Conduct(int Attacks = 0, int Rash = 0, int Overtaken = 0, bool HalfLost = false);

/// <summary>
/// Parties automatiques entre Synthétiques (n° 1932, 1933) : les quatre tempéraments s'affrontent deux à deux, places
/// échangées, sur les mêmes graines. Une partie se juge sur les provinces tenues, puis sur la valeur des forces
/// restantes (n° 747). Chaque partie a son propre état : elles se jouent en parallèle sans changer de résultat.
/// </summary>
public sealed class Tournament(string data, string situation)
{
    /// <summary>Leviers de la tranche 2 et l'événement du journal qui prouve leur usage (n° 1933).</summary>
    public static readonly IReadOnlyList<(string Name, string Event)> Levers =
    [
        ("déplacer", "ForceDeparted"),
        ("coloniser", "ColonyFounded"),
        ("défendre", "ObjectiveChosen:Defend"),
        ("contester", "ObjectiveChosen:Contest"),
        ("reconnaître", "ObjectiveChosen:Scout"),
        ("feu libre", "EngagementSet:Free"),
        ("parts d'échange", "SharesSet"),
        ("signer un traité", "TreatySigned"),
        ("rompre un traité", "TreatyBroken"),
    ];

    private readonly TrialSetup _setup = new(File.ReadAllText(Path.Combine(data, "situations", situation + ".json")),
        File.ReadAllText(Path.Combine(data, "trials.json")));
    private readonly Catalog _catalog = CatalogLoader.LoadFromDirectory(data);
    private readonly IReadOnlyDictionary<string, BuildingDef> _buildings = BuildingLoader.Load(Path.Combine(data, "buildings.json"));
    private readonly MarketRules _market = MarketRulesLoader.Load(Path.Combine(data, "market.json"));
    private readonly GenerationRules _generation = GenerationLoader.Load(Path.Combine(data, "generation.json"));
    private readonly SceneRoutes _routes = SceneRoutesLoader.Load(Path.Combine(data, "scenes.json"));

    /// <summary>
    /// Les six couples, chacun dans les deux places, puis chaque tempérament contre lui-même, sur
    /// <paramref name="seeds"/> graines et dans chaque place de départ. À tempérament égal, seul le camp peut faire la
    /// différence. Quand un camp a une force de plus, chaque partie se joue aussi avec l'avantage dans l'autre camp.
    /// </summary>
    public IReadOnlyList<GameResult> Play(int seeds, int shifts, Trial trial = Trial.Equal)
    {
        var tempers = Enum.GetValues<NationTemper>();
        int[] camps = trial == Trial.Extra ? [0, 1] : [0];
        var games = (from a in tempers from b in tempers from place in Enumerable.Range(0, _setup.Places) from camp in camps
                     from seed in Enumerable.Range(1, seeds) select (a, b, place, camp, seed)).ToList();
        return [.. games.AsParallel().AsOrdered().Select(g => PlayOne(g.a, g.b, g.seed, shifts, trial, g.place, g.camp))];
    }

    public GameResult PlayOne(NationTemper a, NationTemper b, int seed, int shifts, Trial trial = Trial.Equal, int place = 0, int favoured = 0)
    {
        var world = SituationLoader.Parse(_setup.Build(trial, place, favoured, seed));
        var majors = world.Nations.Where(n => n.Kind == NationKind.Major).ToList();
        (majors[0].Temper, majors[1].Temper) = (a, b);

        var watch = new BattleWatch(new NavalEngine(_catalog), _catalog, world);
        var loop = StrategicLoop.Create(world, _buildings, _market, generation: _generation, routes: _routes,
            scenes: [new NavalScene(watch)]);
        SystemGenerator.Fill(world, _generation, loop.Journal);
        new Synthetics(_catalog).Play(loop, world.Cycle + (long)shifts * UniversalClock.CyclesPerShift);

        int provincesA = world.ProvincesOf(majors[0].Id).Count(), provincesB = world.ProvincesOf(majors[1].Id).Count();
        int valueA = BattleWatch.ValueOf(_catalog, world, majors[0].Id), valueB = BattleWatch.ValueOf(_catalog, world, majors[1].Id);
        int order = (provincesA, valueA).CompareTo((provincesB, valueB));
        var levers = Levers.Where(l => loop.Journal.Events.Any(e => e.Type.StartsWith(l.Event, StringComparison.Ordinal)))
            .Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        // Seuls les choix nouveaux sont écrits au journal : leur suite suffit à reconnaître une partie déjà jouée.
        string choices = string.Join(";", loop.Journal.Events.Where(e => e.Phase == Synthetics.Phase && e.Type.StartsWith("ObjectiveChosen", StringComparison.Ordinal))
            .Select(e => $"{e.Impulse}:{e.Source}:{e.Type}:{e.Target}"));
        return new GameResult(a, b, seed, order == 0 ? null : order > 0 ? 0 : 1, provincesA, provincesB, valueA, valueB, levers, choices)
        {
            Place = place, Favoured = trial == Trial.Extra ? favoured : null,
            ConductA = ConductOf(majors[0]), ConductB = ConductOf(majors[1]),
        };

        Conduct ConductOf(Nation nation)
        {
            int rank = world.Nations.ToList().IndexOf(nation);
            var attacks = loop.Journal.Events.Where(e => e.Type == Synthetics.AttackLaunched && e.Source == rank).ToList();
            return new Conduct(attacks.Count, attacks.Count(e => e.Values[0] < e.Values[1]),
                watch.Overtaken.GetValueOrDefault(rank), watch.HalfLost.Contains(rank));
        }
    }

    /// <summary>
    /// Tableau des résultats et verdict sur les critères du n° 1933. Chaque série dit combien de ses parties diffèrent
    /// vraiment (n° 2009) : cent graines qui donnent trois parties ne valent que trois mesures.
    /// </summary>
    public static void Print(IReadOnlyList<GameResult> games, TextWriter output)
    {
        output.WriteLine($"{games.Count} parties, A gagne {games.Count(g => g.Winner == 0)}, B gagne {games.Count(g => g.Winner == 1)}, égalités {games.Count(g => g.Winner is null)}");
        foreach (var pair in games.GroupBy(g => (g.A, g.B)))
            output.WriteLine($"  A {pair.Key.A,-10} B {pair.Key.B,-10} A gagne {pair.Count(g => g.Winner == 0),4}, B gagne {pair.Count(g => g.Winner == 1),4}, " +
                $"égalités {pair.Count(g => g.Winner is null),4}, provinces {pair.Average(g => g.ProvincesA):0.0} / {pair.Average(g => g.ProvincesB):0.0}, " +
                $"parties différentes {pair.Select(g => (g.Place, g.Favoured, g.Choices)).Distinct().Count()} sur {pair.Count()}, " +
                ConductLine([.. pair.Select(g => g.ConductA), .. pair.Select(g => g.ConductB)], pair.Count(HalfLost), pair.Count()));
        // Conduite de chaque tempérament, sur toutes ses parties : la place et l'adversaire n'y changent rien (n° 2057).
        foreach (var temper in Enum.GetValues<NationTemper>())
        {
            Conduct[] own = [.. games.Where(g => g.A == temper).Select(g => g.ConductA), .. games.Where(g => g.B == temper).Select(g => g.ConductB)];
            output.WriteLine($"conduite {temper,-10} {ConductLine(own, own.Count(c => c.HalfLost), own.Length)}");
        }
        int rash = games.Sum(g => g.ConductA.Rash + g.ConductB.Rash), half = Percent(games.Count(HalfLost), games.Count);
        output.WriteLine($"attaques lancées sous l'avantage voulu : {rash} : {(rash == 0 ? "tenu" : "RATÉ, aucune")}");
        output.WriteLine($"moitié de la valeur perdue en une bataille : {half} % des parties : {(half <= 25 ? "tenu" : "RATÉ, 25 % au plus")}");
        var control = games.Where(g => g.A == g.B).ToList();
        int place = Percent(control.Count(g => g.Winner == 0), control.Count(g => g.Winner is not null));
        output.WriteLine($"contrôle, à tempérament égal : A gagne {place} % des parties décidées : {(place is >= 45 and <= 55 ? "tenu" : "RATÉ, entre 45 et 55 %")}");
        games = [.. games.Where(g => g.A != g.B)];
        foreach (var temper in Enum.GetValues<NationTemper>())
        {
            var played = games.Where(g => g.A == temper || g.B == temper).ToList();
            int share = Percent(played.Count(g => (g.Winner == 0 ? g.A : g.Winner == 1 ? g.B : (NationTemper?)null) == temper), played.Count);
            output.WriteLine($"tempérament {temper,-10} gagne {share,3} % de ses parties : {(share <= 60 ? "tenu" : "RATÉ, 60 % au plus")}");
        }
        foreach (var (name, _) in Levers)
        {
            int share = Percent(games.Count(g => g.Levers.Contains(name)), games.Count);
            output.WriteLine($"levier {name,-17} dans {share,3} % des parties : {(share >= 10 ? "tenu" : "RATÉ, 10 % au moins")}");
        }
    }

    private static bool HalfLost(GameResult game) => game.ConductA.HalfLost || game.ConductB.HalfLost;

    private static string ConductLine(IReadOnlyCollection<Conduct> conducts, int halfLost, int games) =>
        $"attaques {conducts.Sum(c => c.Attacks)}, dont {conducts.Sum(c => c.Rash)} lancées et {conducts.Sum(c => c.Overtaken)} engagées sous l'avantage voulu, " +
        $"moitié perdue {Percent(halfLost, games)} %";

    private static int Percent(int part, int whole) => whole == 0 ? 0 : (int)Math.Round(100.0 * part / whole);
}
