namespace SpaceOpera.Bench;

using System.Text.Json.Nodes;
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
    int ValueA, int ValueB, IReadOnlySet<string> Levers, string Choices);

/// <summary>
/// Parties automatiques entre Synthétiques (n° 1932, 1933) : les trois tempéraments s'affrontent deux à deux, places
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

    private readonly string _situation = File.ReadAllText(Path.Combine(data, "situations", situation + ".json"));
    private readonly Catalog _catalog = CatalogLoader.LoadFromDirectory(data);
    private readonly IReadOnlyDictionary<string, BuildingDef> _buildings = BuildingLoader.Load(Path.Combine(data, "buildings.json"));
    private readonly MarketRules _market = MarketRulesLoader.Load(Path.Combine(data, "market.json"));
    private readonly GenerationRules _generation = GenerationLoader.Load(Path.Combine(data, "generation.json"));
    private readonly SceneRoutes _routes = SceneRoutesLoader.Load(Path.Combine(data, "scenes.json"));

    /// <summary>
    /// Les trois couples, chacun dans les deux places, puis chaque tempérament contre lui-même, sur
    /// <paramref name="seeds"/> graines : 9 × graines parties. À tempérament égal, seule la place peut faire la différence.
    /// </summary>
    public IReadOnlyList<GameResult> Play(int seeds, int shifts)
    {
        var tempers = Enum.GetValues<NationTemper>();
        var games = (from a in tempers from b in tempers from seed in Enumerable.Range(1, seeds) select (a, b, seed)).ToList();
        return [.. games.AsParallel().AsOrdered().Select(g => PlayOne(g.a, g.b, g.seed, shifts))];
    }

    public GameResult PlayOne(NationTemper a, NationTemper b, int seed, int shifts)
    {
        var json = JsonNode.Parse(_situation)!;
        json["seed"] = seed;
        var world = SituationLoader.Parse(json.ToJsonString());
        var majors = world.Nations.Where(n => n.Kind == NationKind.Major).ToList();
        (majors[0].Temper, majors[1].Temper) = (a, b);

        var loop = StrategicLoop.Create(world, _buildings, _market, generation: _generation, routes: _routes,
            scenes: [new NavalScene(new NavalEngine(_catalog))]);
        SystemGenerator.Fill(world, _generation, loop.Journal);
        new Synthetics(_catalog).Play(loop, world.Cycle + (long)shifts * UniversalClock.CyclesPerShift);

        int provincesA = world.ProvincesOf(majors[0].Id).Count(), provincesB = world.ProvincesOf(majors[1].Id).Count();
        int valueA = Value(world, majors[0].Id), valueB = Value(world, majors[1].Id);
        int order = (provincesA, valueA).CompareTo((provincesB, valueB));
        var levers = Levers.Where(l => loop.Journal.Events.Any(e => e.Type.StartsWith(l.Event, StringComparison.Ordinal)))
            .Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        // Seuls les choix nouveaux sont écrits au journal : leur suite suffit à reconnaître une partie déjà jouée.
        string choices = string.Join(";", loop.Journal.Events.Where(e => e.Phase == Synthetics.Phase && e.Type.StartsWith("ObjectiveChosen", StringComparison.Ordinal))
            .Select(e => $"{e.Impulse}:{e.Source}:{e.Type}:{e.Target}"));
        return new GameResult(a, b, seed, order == 0 ? null : order > 0 ? 0 : 1, provincesA, provincesB, valueA, valueB, levers, choices);
    }

    /// <summary>Valeur militaire restante d'une nation : les points de ses vaisseaux en service, pesés par leur défense.</summary>
    private int Value(World world, string nation) => world.Forces.Where(f => f.Nation == nation).SelectMany(world.ShipsOf)
        .Where(s => s.Fate == ShipFate.InService)
        .Select(s => ShipBuilder.FromFleet(_catalog, s, 0, 0, 0, Vec2.Zero, 0))
        .Sum(s => s.Points * SpaceOpera.Core.Battle.ReadinessRules.Of(s, []).Defense / 100);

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
                $"parties différentes {pair.Select(g => g.Choices).Distinct(StringComparer.Ordinal).Count()} sur {pair.Count()}");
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

    private static int Percent(int part, int whole) => whole == 0 ? 0 : (int)Math.Round(100.0 * part / whole);
}
