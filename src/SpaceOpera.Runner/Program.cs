// Lanceur en console. Commandes :
//   designs [dossier]          valeurs dérivées des modèles (remplace calc.py)
//   scenarios                  liste des scénarios de scenarios.json
//   run [scénario] [graine]    une bataille, empreinte du journal et décompte des événements
//   duels [scénario] [--n N] [--doctrine camp=id]... [--db fichier.sqlite] [--full]
//                              lot de N duels à graines 1..N (défaut : seeds du scénario) : taux de victoire
//                              du défenseur avec intervalle de Wilson, issues, durée ; export SQLite avec --db
//                              (battles ; --full ajoute events, snapshots et contacts)
// Option commune : --data dossier (défaut : data).
using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string command = args.Length > 0 ? args[0] : "designs";
switch (command)
{
    case "designs":
    {
        var catalog = CatalogLoader.LoadFromDirectory(args.Length > 1 ? args[1] : "data");
        Console.WriteLine("design            cells  mass  accel  prod  dem  1flank  crew/cap  hyper  points  upkeep  bays");
        foreach (var d in catalog.Designs.Values)
        {
            var s = DesignStats.Compute(d, catalog);
            Console.WriteLine($"{s.DesignId,-17} {s.Cells,5} {s.Mass,5:0} {s.Acceleration,6:0.00} {s.EnergyProduced,5} {s.EnergyDemand,4} {s.EnergyDemandOneFlank,7} {s.Crew,4}/{s.CommandCapacity,-4} {(s.HyperMaxMass?.ToString("0") ?? "local"),6} {s.Points,7:0} {s.Upkeep,7:0} {s.BaySlots,5}");
        }
        return 0;
    }
    case "scenarios":
    {
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        foreach (var sc in catalog.Scenarios.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            var points = ScenarioBuilder.PointsBySide(catalog, sc);
            Console.WriteLine($"{sc.Id,-26} {sc.Seeds,5} graines  points {string.Join(" / ", points.Select(kv => $"camp {kv.Key} : {kv.Value}"))}");
            Console.WriteLine($"  {sc.Description}");
        }
        return 0;
    }
    case "run":
    {
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = catalog.Scenario(positional.Count > 0 ? positional[0] : DemoBattle.ScenarioId);
        ulong seed = positional.Count > 1 ? ulong.Parse(positional[1], CultureInfo.InvariantCulture) : 1UL;
        var replay = BattleRunner.Play(catalog, scenario, seed, Doctrines(args), keepSnapshots: false);
        var journal = replay.Journal;
        Console.WriteLine($"{scenario.Id} seed {seed}: {replay.Outcome.Reason} after {journal.Events.Count} events, fingerprint {journal.Fingerprint()}");
        foreach (var g in journal.Events.GroupBy(e => e.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"  {g.Key,-20} {g.Count()}");
        return 0;
    }
    case "events":
    {
        // events scénario graine [type...] : liste les événements d'une bataille, filtrés par type.
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = catalog.Scenario(positional[0]);
        ulong seed = ulong.Parse(positional[1], CultureInfo.InvariantCulture);
        var types = positional.Skip(2).ToHashSet(StringComparer.Ordinal);
        var replay = BattleRunner.Play(catalog, scenario, seed, Doctrines(args), keepSnapshots: false);
        foreach (var e in replay.Journal.Events.Where(e => types.Count == 0 || types.Contains(e.Type)))
            Console.WriteLine($"R{e.Round,-3} #{e.Id.Value,-5} {e.Phase,-9} {e.Type,-18} {e.Source,3} -> {e.Target,3} [{string.Join(" ", e.Values.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)))}]{(e.Cause is { } c ? $" cause #{c.Value}" : "")}");
        return 0;
    }
    case "duels":
    {
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = catalog.Scenario(positional.Count > 0 ? positional[0] : DemoBattle.ScenarioId);
        int n = Option(args, "--n") is { } nText ? int.Parse(nText, CultureInfo.InvariantCulture) : scenario.Seeds;
        var doctrines = Doctrines(args);
        var focus = new SideId(scenario.Defender ?? 0);
        string batch = $"{scenario.Id} {string.Join(" ", doctrines.Select(kv => $"{kv.Key}={kv.Value}"))}".Trim();
        var sides = scenario.Squadrons.GroupBy(q => q.Side).OrderBy(g => g.Key).ToDictionary(
            g => g.Key.ToString(CultureInfo.InvariantCulture),
            g => new
            {
                doctrine = doctrines.GetValueOrDefault(g.Key) ?? g.First().Doctrine,
                ships = g.SelectMany(q => q.Ships).Select(sh => sh.Design).ToList(),
                points = ScenarioBuilder.PointsBySide(catalog, scenario)[g.Key],
            });
        string sidesJson = System.Text.Json.JsonSerializer.Serialize(sides);
        string? dbPath = Option(args, "--db");
        using var export = dbPath is null ? null : new SpaceOpera.Runner.SqliteExport(dbPath, args.Contains("--full"));

        int wins = 0;
        long rounds = 0;
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (ulong seed = 1; seed <= (ulong)n; seed++)
        {
            var state = ScenarioBuilder.Build(catalog, scenario, seed, doctrines);
            var perRound = new List<BattleState>();
            var replay = BattleRunner.Play(state, keepSnapshots: false,
                afterRound: export is not null && args.Contains("--full") ? (st, _) => perRound.Add(st.Clone()) : null);
            if (replay.Outcome.Winner == focus) wins++;
            rounds += state.Round;
            reasons[replay.Outcome.Reason] = reasons.GetValueOrDefault(replay.Outcome.Reason) + 1;
            if (export is not null)
            {
                long id = export.AddBattle(batch, scenario.Id, seed, sidesJson, replay.Outcome, state, replay.Journal);
                foreach (var snapshot in perRound) export.AddRound(id, snapshot);
            }
        }
        var ci = SpaceOpera.Core.Statistics.WinRate.Wilson(wins, n);
        Console.WriteLine($"{scenario.Id} : {n} duels ({batch})");
        Console.WriteLine($"camp {focus.Value}{(scenario.Defender is null ? "" : " (défenseur)")} : {wins}/{n} = {100.0 * wins / n:0.0} % [{100 * ci.Low:0.0} ; {100 * ci.High:0.0}]");
        Console.WriteLine($"durée moyenne : {(double)rounds / n:0.0} rounds");
        foreach (var (reason, count) in reasons) Console.WriteLine($"  {reason,-20} {count}");
        if (dbPath is not null) Console.WriteLine($"export : {dbPath}");
        return 0;
    }
    default:
        Console.Error.WriteLine($"Commande inconnue : {command}");
        return 1;
}

static string? Option(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

/// <summary>Arguments hors options, après la commande.</summary>
static List<string> Positional(string[] args)
{
    string[] withValue = ["--data", "--n", "--doctrine", "--db"];
    var result = new List<string>();
    for (int i = 1; i < args.Length; i++)
    {
        if (withValue.Contains(args[i])) { i++; continue; }
        if (args[i].StartsWith("--", StringComparison.Ordinal)) continue;
        result.Add(args[i]);
    }
    return result;
}

/// <summary>--doctrine camp=id, répétable : remplace la doctrine de toutes les escadres du camp.</summary>
static Dictionary<int, string> Doctrines(string[] args)
{
    var result = new Dictionary<int, string>();
    for (int i = 1; i + 1 < args.Length; i++)
        if (args[i] == "--doctrine" && args[i + 1].Split('=') is [var side, var id])
            result[int.Parse(side, CultureInfo.InvariantCulture)] = id;
    return result;
}

